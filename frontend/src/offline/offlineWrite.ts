import { OFFLINE_QUEUED_EVENT, emitOfflineEvent } from './events';
import {
  cacheEntity,
  currentScope,
  enqueueOfflineOp,
  isNetworkError,
  isOffline,
  newIdempotencyKey,
} from './queue';
import type { OfflineWriteSpec } from './types';

/**
 * 所有核心写操作的离线入口。
 *
 * 语义：
 * - 在线：照常打后端，业务失败原样抛出，不写队列；
 * - 离线 / 网络层失败：写入 IndexedDB 队列，立即返回乐观 DTO，交互不中断；
 * - 服务端明确拒绝（4xx/5xx）：不写队列，交给原有 request 拦截器提示，避免无限重放。
 */
export async function withOfflineWrite<T>(
  online: () => Promise<T>,
  makeSpec: () => OfflineWriteSpec<T> | Promise<OfflineWriteSpec<T>>,
): Promise<T> {
  if (!isOffline()) {
    try {
      return await online();
    } catch (err) {
      if (!isNetworkError(err)) throw err;
      return queueAndReturn(makeSpec);
    }
  }
  return queueAndReturn(makeSpec);
}

async function queueAndReturn<T>(makeSpec: () => OfflineWriteSpec<T> | Promise<OfflineWriteSpec<T>>): Promise<T> {
  const spec = await makeSpec();
  await enqueueOfflineOp({
    entity: spec.entity,
    action: spec.action,
    method: spec.method,
    url: spec.url,
    params: spec.params,
    body: spec.body,
    entityId: spec.entityId,
    baseSnapshot: spec.baseSnapshot,
    tempId: typeof spec.optimistic === 'object' && spec.optimistic !== null
      ? (spec.optimistic as { id?: number }).id
      : undefined,
    idempotencyKey: newIdempotencyKey(currentScope(), spec.entity, spec.action),
  });
  // 镜像里也写入乐观副本：离线期间再次打开页面仍能看到自己刚写的内容。
  const optimisticEntity = spec.optimistic as { id?: number };
  // comment / delete / reorder 的返回值不是实体本身，不能写进实体镜像。
  const isEntityResult = !['comment', 'delete', 'reorder'].includes(spec.action);
  if (isEntityResult && typeof optimisticEntity.id === 'number') {
    try {
      await cacheEntity(spec.entity, optimisticEntity as { id: number });
    } catch {
      /* 镜像写入失败不影响队列本身 */
    }
  }
  emitOfflineEvent(OFFLINE_QUEUED_EVENT, { entity: spec.entity, action: spec.action });
  return spec.optimistic;
}
