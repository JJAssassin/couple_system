import { ref } from 'vue';
import {
  STORE_ENTITIES,
  STORE_META,
  STORE_QUEUE,
  dbDelete,
  dbDeleteWhere,
  dbGet,
  dbGetAll,
  dbPut,
} from './idb';
import type { CachedEntityRecord, OfflineEntity, OfflineOp, OfflineOpInput } from './types';

/** 队列状态的模块级单例：OfflineBanner / 视图可直接消费，避免层层透传。 */
export const offlinePendingCount = ref(0);
export const offlineFailedCount = ref(0);
export const offlineSyncing = ref(false);
export const offlineLastError = ref('');

/** 当前用户的作用域。用非敏感 profile（localStorage）而非 token，受 XSS 威胁面更小。 */
export function currentScope(): string {
  try {
    const raw = localStorage.getItem('cl_profile');
    if (raw) {
      const profile = JSON.parse(raw) as { id?: number };
      if (typeof profile.id === 'number') return `u:${profile.id}`;
    }
  } catch {
    /* 忽略损坏的缓存 */
  }
  return 'anon';
}

export function currentUserId(): number {
  try {
    const raw = localStorage.getItem('cl_profile');
    if (raw) {
      const profile = JSON.parse(raw) as { id?: number };
      if (typeof profile.id === 'number') return profile.id;
    }
  } catch {
    /* 忽略损坏的缓存 */
  }
  return 0;
}

function makeId(prefix: string): string {
  const uuid = typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function'
    ? crypto.randomUUID()
    : `${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 10)}`;
  return `${prefix}_${uuid}`;
}

/** 幂等键：同一用户 + 同一实体 + 同一操作 + 一个随机后缀，重放时保持不变。 */
export function newIdempotencyKey(scope: string, entity: OfflineEntity, action: string): string {
  return `${scope}|${entity}|${action}|${makeId('idem')}`;
}

export function entityKey(scope: string, entity: OfflineEntity, entityId: number): string {
  return `${scope}|${entity}|${entityId}`;
}

export function isOffline(): boolean {
  return typeof navigator !== 'undefined' && navigator.onLine === false;
}

/** 只把「网络层失败」写入队列；业务 4xx / 5xx 不写，避免把服务端明确拒绝的操作无限重放。 */
export function isNetworkError(err: unknown): boolean {
  const status = (err as { response?: { status?: number } } | undefined)?.response?.status;
  return status === undefined;
}

export async function enqueueOfflineOp(input: OfflineOpInput): Promise<OfflineOp> {
  const scope = input.scope ?? currentScope();
  const op: OfflineOp = {
    ...input,
    id: input.id ?? makeId('op'),
    scope,
    createdAt: input.createdAt ?? new Date().toISOString(),
    attempts: 0,
    status: 'pending',
  };
  await dbPut(STORE_QUEUE, op);
  await refreshOfflineState(scope);
  return op;
}

/** 按创建时间升序返回队列；失败项也返回，由重放逻辑决定是否重试。 */
export async function listOfflineOps(scope = currentScope()): Promise<OfflineOp[]> {
  const all = await dbGetAll<OfflineOp>(STORE_QUEUE);
  return all
    .filter((op) => op.scope === scope)
    .sort((a, b) => a.createdAt.localeCompare(b.createdAt));
}

export async function removeOfflineOp(id: string): Promise<void> {
  const row = await dbGet<OfflineOp>(STORE_QUEUE, id);
  await dbDelete(STORE_QUEUE, id);
  if (row) await refreshOfflineState(row.scope);
}

export async function updateOfflineOp(op: OfflineOp): Promise<void> {
  await dbPut(STORE_QUEUE, op);
  await refreshOfflineState(op.scope);
}

export async function markOfflineOpFailed(id: string, error: string): Promise<void> {
  const op = await dbGet<OfflineOp>(STORE_QUEUE, id);
  if (!op) return;
  await dbPut(STORE_QUEUE, {
    ...op,
    status: 'failed',
    lastError: error.slice(0, 300),
  });
  await refreshOfflineState(op.scope);
}

/** 用户手动重试failed项：重新置为 pending，由 replayOfflineQueue 统一处理。 */
export async function retryFailedOfflineOps(scope = currentScope()): Promise<number> {
  const failed = (await listOfflineOps(scope)).filter((op) => op.status === 'failed');
  for (const op of failed) {
    await dbPut(STORE_QUEUE, { ...op, status: 'pending', lastError: undefined });
  }
  await refreshOfflineState(scope);
  return failed.length;
}

/** 退出登录时必须调用：清空当前 scope 的镜像与队列，防止下一个账号读到上一个人的数据。 */
export async function clearOfflineScope(scope = currentScope()): Promise<void> {
  // 队列记录按 id 存储，无法从 key 判断 scope，必须逐条读取 op.scope 后再删除。
  const queue = await dbGetAll<OfflineOp>(STORE_QUEUE);
  for (const op of queue) if (op.scope === scope) await dbDelete(STORE_QUEUE, op.id);
  await dbDeleteWhere(STORE_ENTITIES, (key) => key.startsWith(`${scope}|`));
  await refreshOfflineState(scope);
}

export async function refreshOfflineState(scope = currentScope()): Promise<void> {
  try {
    const ops = await listOfflineOps(scope);
    offlinePendingCount.value = ops.filter((op) => op.status === 'pending').length;
    offlineFailedCount.value = ops.filter((op) => op.status === 'failed').length;
  } catch {
    offlinePendingCount.value = 0;
    offlineFailedCount.value = 0;
  }
}

/* ---------- 实体镜像 ---------- */

export async function cacheEntities<T extends { id: number }>(
  entity: OfflineEntity,
  items: T[],
  scope = currentScope(),
): Promise<void> {
  for (const item of items) {
    const record: CachedEntityRecord<T & Record<string, unknown>> = {
      key: entityKey(scope, entity, item.id),
      scope,
      entity,
      entityId: item.id,
      data: item as T & Record<string, unknown>,
      updatedAt: new Date().toISOString(),
    };
    await dbPut(STORE_ENTITIES, record);
  }
}

export async function cacheEntity<T extends { id: number }>(
  entity: OfflineEntity,
  item: T,
  scope = currentScope(),
): Promise<void> {
  await cacheEntities(entity, [item], scope);
}

export async function getCachedEntities<T>(
  entity: OfflineEntity,
  scope = currentScope(),
): Promise<T[]> {
  const all = await dbGetAll<CachedEntityRecord<T & Record<string, unknown>>>(STORE_ENTITIES);
  return all
    .filter((row) => row.scope === scope && row.entity === entity)
    .sort((a, b) => b.updatedAt.localeCompare(a.updatedAt))
    .map((row) => row.data);
}

export async function getCachedEntity<T>(
  entity: OfflineEntity,
  id: number,
  scope = currentScope(),
): Promise<T | undefined> {
  const row = await dbGet<CachedEntityRecord<T & Record<string, unknown>>>(
    STORE_ENTITIES,
    entityKey(scope, entity, id),
  );
  return row?.data;
}

export async function removeCachedEntity(
  entity: OfflineEntity,
  id: number,
  scope = currentScope(),
): Promise<void> {
  await dbDelete(STORE_ENTITIES, entityKey(scope, entity, id));
}

/* ---------- 元信息（同步水位线） ---------- */

export async function setOfflineMeta(key: string, value: unknown): Promise<void> {
  await dbPut(STORE_META, { key, value, updatedAt: new Date().toISOString() });
}

export async function getOfflineMeta<T>(key: string): Promise<T | undefined> {
  const row = await dbGet<{ key: string; value: T }>(STORE_META, key);
  return row?.value;
}
