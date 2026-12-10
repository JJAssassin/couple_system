import api from '@/utils/request';
import { fallbackList, rememberList } from '@/offline/cache';
import { buildOptimisticEntity, nextTempId } from '@/offline/optimistic';
import { withOfflineWrite } from '@/offline/offlineWrite';
import { cacheEntity, getCachedEntity, isNetworkError, removeCachedEntity } from '@/offline/queue';
import type { ApiResult, PagedResult, WishDto, WishReq } from '@/types';

export interface WishCompleteReq {
  id: number;
  completeRemark?: string;
  completeImage?: string;
}

type ListParams = { page?: number; pageSize?: number };

export async function listWish(params: ListParams) {
  try {
    const { data } = await api.get('/wish/list', { params });
    return await rememberList('wish', (data as ApiResult<PagedResult<WishDto>>).data);
  } catch (err) {
    if (!isNetworkError(err)) throw err;
    return fallbackList<WishDto>('wish', params, err);
  }
}

export async function getWish(id: number) {
  const { data } = await api.get(`/wish/${id}`);
  const result = (data as ApiResult<WishDto>).data;
  void cacheEntity('wish', result);
  return result;
}

export async function createWish(req: WishReq) {
  return withOfflineWrite<WishDto>(
    async () => {
      const { data } = await api.post('/wish/create', req);
      const result = (data as ApiResult<WishDto>).data;
      void cacheEntity('wish', result);
      return result;
    },
    () => ({
      entity: 'wish',
      action: 'create',
      method: 'POST',
      url: '/wish/create',
      body: req,
      optimistic: buildOptimisticEntity('wish', 'create', req, { id: nextTempId() }) as WishDto,
    }),
  );
}

export async function updateWish(id: number, req: WishReq) {
  return withOfflineWrite<WishDto>(
    async () => {
      const { data } = await api.put('/wish/update', req, { params: { id } });
      const result = (data as ApiResult<WishDto>).data;
      void cacheEntity('wish', result);
      return result;
    },
    async () => ({
      entity: 'wish',
      action: 'update',
      method: 'PUT',
      url: '/wish/update',
      params: { id },
      body: req,
      entityId: id,
      optimistic: buildOptimisticEntity('wish', 'update', req, {
        id,
        existing: await getCachedEntity<Record<string, unknown>>('wish', id),
      }) as WishDto,
    }),
  );
}

export async function deleteWish(id: number) {
  return withOfflineWrite<object>(
    async () => {
      const { data } = await api.delete('/wish/delete', { params: { id } });
      void removeCachedEntity('wish', id);
      return (data as ApiResult<object>).data;
    },
    () => ({
      entity: 'wish',
      action: 'delete',
      method: 'DELETE',
      url: '/wish/delete',
      params: { id },
      entityId: id,
      optimistic: { id },
    }),
  );
}

export async function claimWish(id: number) {
  return withOfflineWrite<WishDto>(
    async () => {
      const { data } = await api.put('/wish/claim', { id });
      const result = (data as ApiResult<WishDto>).data;
      void cacheEntity('wish', result);
      return result;
    },
    async () => ({
      entity: 'wish',
      action: 'claim',
      method: 'PUT',
      url: '/wish/claim',
      body: { id },
      entityId: id,
      optimistic: buildOptimisticEntity('wish', 'claim', { id }, {
        id,
        existing: await getCachedEntity<Record<string, unknown>>('wish', id),
      }) as WishDto,
    }),
  );
}

export async function completeWish(req: WishCompleteReq) {
  return withOfflineWrite<WishDto>(
    async () => {
      const { data } = await api.put('/wish/complete', req);
      const result = (data as ApiResult<WishDto>).data;
      void cacheEntity('wish', result);
      return result;
    },
    async () => ({
      entity: 'wish',
      action: 'complete',
      method: 'PUT',
      url: '/wish/complete',
      body: req,
      entityId: req.id,
      optimistic: buildOptimisticEntity('wish', 'complete', req, {
        id: req.id,
        existing: await getCachedEntity<Record<string, unknown>>('wish', req.id),
      }) as WishDto,
    }),
  );
}

// 拖拽排序：传入当前可见列表的完整有序 id 列表，后端按索引重写 SortOrder
export async function reorderWishes(ids: number[]) {
  return withOfflineWrite<object>(
    async () => {
      const { data } = await api.post('/wish/reorder', { ids });
      return (data as ApiResult<object>).data;
    },
    () => ({
      entity: 'wish',
      action: 'reorder',
      method: 'POST',
      url: '/wish/reorder',
      body: { ids },
      optimistic: { ids, success: true },
    }),
  );
}
