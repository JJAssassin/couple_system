import type { PagedResult } from '@/types';
import { cacheEntities, getCachedEntities } from './queue';
import type { OfflineEntity } from './types';

/** 在线列表成功后写入 IndexedDB 镜像，供断网时读取。 */
export async function rememberList<T extends { id: number }>(
  entity: OfflineEntity,
  result: PagedResult<T>,
): Promise<PagedResult<T>> {
  try {
    await cacheEntities(entity, result.items);
  } catch {
    /* 镜像失败不影响在线主流程 */
  }
  return result;
}

/** 网络失败时从本地镜像返回最近一次列表；没有镜像则继续抛出原错误。 */
export async function fallbackList<T>(
  entity: OfflineEntity,
  params: { page?: number; pageSize?: number },
  err: unknown,
): Promise<PagedResult<T>> {
  const items = await getCachedEntities<T>(entity);
  if (!items.length) throw err;
  return {
    items,
    total: items.length,
    page: params.page ?? 1,
    pageSize: params.pageSize ?? items.length,
  };
}
