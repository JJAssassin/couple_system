import api from '@/utils/request';
import { emitOfflineSynced } from './events';
import {
  cacheEntity,
  currentScope,
  isNetworkError,
  isOffline,
  listOfflineOps,
  offlineLastError,
  offlineSyncing,
  removeCachedEntity,
  removeOfflineOp,
  updateOfflineOp,
} from './queue';
import type { OfflineOp } from './types';

function unwrap(data: unknown): unknown {
  if (data && typeof data === 'object' && 'success' in data) {
    return (data as { data?: unknown }).data;
  }
  return data;
}

/**
 * 离线期间可能出现「先新建（临时 id）再编辑/删除」的链式操作。
 * 重放时把临时 id 替换为服务端真实 id，否则后续请求必然 404/参数错误。
 */
function normalizeOp(op: OfflineOp, idMap: Map<number, number>): OfflineOp {
  if (!idMap.size) return op;
  const replace = (value: unknown): unknown =>
    typeof value === 'number' && idMap.has(value) ? idMap.get(value)! : value;

  const params = op.params ? { ...op.params } : undefined;
  if (params) {
    for (const key of ['id', 'diaryId', 'wishId', 'todoId', 'boardId']) {
      if (key in params) params[key] = replace(params[key]);
    }
  }

  let body = op.body;
  if (body && typeof body === 'object' && !Array.isArray(body)) {
    body = { ...(body as Record<string, unknown>) };
    for (const key of ['id', 'diaryId', 'wishId', 'todoId', 'boardId']) {
      if (key in (body as Record<string, unknown>)) {
        (body as Record<string, unknown>)[key] = replace((body as Record<string, unknown>)[key]);
      }
    }
    if ('ids' in (body as Record<string, unknown>) && Array.isArray((body as Record<string, unknown>).ids)) {
      (body as Record<string, unknown>).ids = ((body as Record<string, unknown>).ids as unknown[]).map(replace);
    }
  }

  return {
    ...op,
    params,
    body,
    entityId: op.entityId === undefined ? undefined : (replace(op.entityId) as number),
  };
}

function errorText(err: unknown): string {
  const body = (err as { response?: { data?: { msg?: string } } })?.response?.data;
  if (body?.msg) return body.msg;
  return err instanceof Error ? err.message : '未知错误';
}

/**
 * 联网后按 FIFO 重放离线写队列。
 * 幂等由 Idempotency-Key + 后端中间件共同保证：同一条 op 即使重复投递也只执行一次。
 */
export async function replayOfflineQueue(): Promise<void> {
  if (offlineSyncing.value || isOffline()) return;
  const scope = currentScope();
  const ops = (await listOfflineOps(scope)).filter((op) => op.status === 'pending');
  if (!ops.length) {
    offlineLastError.value = '';
    return;
  }

  offlineSyncing.value = true;
  offlineLastError.value = '';
  const tempToReal = new Map<number, number>();
  try {
    for (const op of ops) {
      const current = await refreshOp(op);
      if (!current || current.scope !== scope) continue;
      const normalized = normalizeOp(current, tempToReal);
      try {
        const res = await api.request({
          method: normalized.method,
          url: normalized.url,
          data: normalized.body,
          params: normalized.params,
          headers: {
            'Idempotency-Key': current.idempotencyKey,
            'X-Offline-Replay': '1',
          },
        });
        const result = unwrap(res.data);
        const realId = (result as { id?: unknown } | undefined)?.id;
        const isEntityResult = !['comment', 'delete', 'reorder'].includes(current.action);
        if (isEntityResult && result && typeof result === 'object' && typeof realId === 'number') {
          await cacheEntity(current.entity, result as { id: number }, scope);
          if (typeof current.tempId === 'number' && current.tempId < 0) {
            tempToReal.set(current.tempId, realId);
            await removeCachedEntity(current.entity, current.tempId, scope);
          }
        }
        await removeOfflineOp(current.id);
        emitOfflineSynced({
          entity: current.entity,
          action: current.action,
          tempId: current.tempId,
          entityId: (result as { id?: number } | undefined)?.id ?? current.entityId,
          result,
        });
      } catch (err) {
        // 网络层错误：保留 pending，下次 online / 定时重试。
        // 业务错误（4xx/5xx）：标记 failed，停止自动重放，等人工处理，避免无限重试。
        const keepPending = isNetworkError(err);
        await updateOfflineOp({
          ...current,
          attempts: current.attempts + 1,
          status: keepPending ? 'pending' : 'failed',
          lastError: errorText(err),
        });
        offlineLastError.value = keepPending
          ? errorText(err)
          : `有 ${current.entity} 修改未能同步：${errorText(err)}`;
        break;
      }
    }
  } finally {
    offlineSyncing.value = false;
  }
}

async function refreshOp(op: OfflineOp): Promise<OfflineOp | undefined> {
  const ops = await listOfflineOps(op.scope);
  return ops.find((item) => item.id === op.id);
}
