import api from '@/utils/request';
import { fallbackList, rememberList } from '@/offline/cache';
import { buildOptimisticEntity, nextTempId } from '@/offline/optimistic';
import { withOfflineWrite } from '@/offline/offlineWrite';
import { cacheEntity, getCachedEntity, isNetworkError, removeCachedEntity } from '@/offline/queue';
import type { ApiResult, PagedResult, BoardMessageDto, BoardMessageReq } from '@/types';

export interface BoardMessageIdReq { id: number; }
export interface BoardReactionReq { id: number; emojiKey: string; }

type ListParams = { page?: number; pageSize?: number };

export async function listBoard(params: ListParams) {
  try {
    const { data } = await api.get('/board/list', { params });
    return await rememberList('board', (data as ApiResult<PagedResult<BoardMessageDto>>).data);
  } catch (err) {
    if (!isNetworkError(err)) throw err;
    return fallbackList<BoardMessageDto>('board', params, err);
  }
}

export async function getBoard(id: number) {
  const { data } = await api.get(`/board/${id}`);
  const result = (data as ApiResult<BoardMessageDto>).data;
  void cacheEntity('board', result);
  return result;
}

export async function createBoard(req: BoardMessageReq) {
  return withOfflineWrite<BoardMessageDto>(
    async () => {
      const { data } = await api.post('/board/create', req);
      const result = (data as ApiResult<BoardMessageDto>).data;
      void cacheEntity('board', result);
      return result;
    },
    () => ({
      entity: 'board',
      action: 'create',
      method: 'POST',
      url: '/board/create',
      body: req,
      optimistic: buildOptimisticEntity('board', 'create', req, { id: nextTempId() }) as BoardMessageDto,
    }),
  );
}

export async function updateBoard(id: number, req: BoardMessageReq) {
  return withOfflineWrite<BoardMessageDto>(
    async () => {
      const { data } = await api.put('/board/update', req, { params: { id } });
      const result = (data as ApiResult<BoardMessageDto>).data;
      void cacheEntity('board', result);
      return result;
    },
    async () => ({
      entity: 'board',
      action: 'update',
      method: 'PUT',
      url: '/board/update',
      params: { id },
      body: req,
      entityId: id,
      optimistic: buildOptimisticEntity('board', 'update', req, {
        id,
        existing: await getCachedEntity<Record<string, unknown>>('board', id),
      }) as BoardMessageDto,
    }),
  );
}

export async function deleteBoard(id: number) {
  return withOfflineWrite<object>(
    async () => {
      const { data } = await api.delete('/board/delete', { params: { id } });
      void removeCachedEntity('board', id);
      return (data as ApiResult<object>).data;
    },
    () => ({
      entity: 'board',
      action: 'delete',
      method: 'DELETE',
      url: '/board/delete',
      params: { id },
      entityId: id,
      optimistic: { id },
    }),
  );
}

export async function pinBoard(req: BoardMessageIdReq) {
  return withOfflineWrite<BoardMessageDto>(
    async () => {
      const { data } = await api.put('/board/pin', req);
      const result = (data as ApiResult<BoardMessageDto>).data;
      void cacheEntity('board', result);
      return result;
    },
    async () => ({
      entity: 'board',
      action: 'pin',
      method: 'PUT',
      url: '/board/pin',
      body: req,
      entityId: req.id,
      optimistic: buildOptimisticEntity('board', 'pin', req, {
        id: req.id,
        existing: await getCachedEntity<Record<string, unknown>>('board', req.id),
      }) as BoardMessageDto,
    }),
  );
}

export async function addReaction(req: BoardReactionReq) {
  return withOfflineWrite<BoardMessageDto>(
    async () => {
      const { data } = await api.post('/board/reaction', req);
      const result = (data as ApiResult<BoardMessageDto>).data;
      void cacheEntity('board', result);
      return result;
    },
    async () => ({
      entity: 'board',
      action: 'reaction',
      method: 'POST',
      url: '/board/reaction',
      body: req,
      entityId: req.id,
      optimistic: buildOptimisticEntity('board', 'reaction', req, {
        id: req.id,
        existing: await getCachedEntity<Record<string, unknown>>('board', req.id),
      }) as BoardMessageDto,
    }),
  );
}
