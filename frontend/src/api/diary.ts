import api from '@/utils/request';
import { fallbackList, rememberList } from '@/offline/cache';
import { buildOptimisticEntity, nextTempId } from '@/offline/optimistic';
import { withOfflineWrite } from '@/offline/offlineWrite';
import {
  cacheEntity,
  currentUserId,
  getCachedEntity,
  isNetworkError,
  removeCachedEntity,
} from '@/offline/queue';
import type {
  ApiResult,
  PagedResult,
  DiaryDto,
  DiaryReq,
  DiaryCommentDto,
  DiaryCommentReq,
} from '@/types';

type ListParams = { page?: number; pageSize?: number; author?: 'all' | 'mine' | 'partner' };

export async function listDiary(params: ListParams): Promise<PagedResult<DiaryDto>> {
  try {
    const { data } = await api.get('/diary/list', { params });
    return await rememberList('diary', (data as ApiResult<PagedResult<DiaryDto>>).data);
  } catch (err) {
    if (!isNetworkError(err)) throw err;
    return fallbackList<DiaryDto>('diary', params, err);
  }
}

export async function getDiary(id: number) {
  const { data } = await api.get(`/diary/${id}`);
  const result = (data as ApiResult<DiaryDto>).data;
  void cacheEntity('diary', result);
  return result;
}

export async function createDiary(req: DiaryReq) {
  return withOfflineWrite<DiaryDto>(
    async () => {
      const { data } = await api.post('/diary/create', req);
      const result = (data as ApiResult<DiaryDto>).data;
      void cacheEntity('diary', result);
      return result;
    },
    () => ({
      entity: 'diary',
      action: 'create',
      method: 'POST',
      url: '/diary/create',
      body: req,
      optimistic: buildOptimisticEntity('diary', 'create', req, { id: nextTempId() }) as DiaryDto,
    }),
  );
}

export async function updateDiary(id: number, req: DiaryReq) {
  return withOfflineWrite<DiaryDto>(
    async () => {
      const { data } = await api.put('/diary/update', req, { params: { id } });
      const result = (data as ApiResult<DiaryDto>).data;
      void cacheEntity('diary', result);
      return result;
    },
    async () => {
      const existing = await getCachedEntity<Record<string, unknown>>('diary', id);
      return {
        entity: 'diary',
        action: 'update',
        method: 'PUT',
        url: '/diary/update',
        params: { id },
        body: req,
        entityId: id,
        baseSnapshot: existing,
        optimistic: buildOptimisticEntity('diary', 'update', req, { id, existing }) as DiaryDto,
      };
    },
  );
}

export async function deleteDiary(id: number) {
  return withOfflineWrite<object>(
    async () => {
      const { data } = await api.delete('/diary/delete', { params: { id } });
      void removeCachedEntity('diary', id);
      return (data as ApiResult<object>).data;
    },
    () => ({
      entity: 'diary',
      action: 'delete',
      method: 'DELETE',
      url: '/diary/delete',
      params: { id },
      entityId: id,
      optimistic: { id },
    }),
  );
}

export async function listComments(diaryId: number) {
  const { data } = await api.get('/diary/comment/list', { params: { diaryId } });
  return (data as ApiResult<DiaryCommentDto[]>).data;
}

export async function addComment(req: DiaryCommentReq) {
  return withOfflineWrite<DiaryCommentDto>(
    async () => {
      const { data } = await api.post('/diary/comment/create', req);
      return (data as ApiResult<DiaryCommentDto>).data;
    },
    () => ({
      entity: 'diary',
      action: 'comment',
      method: 'POST',
      url: '/diary/comment/create',
      body: req,
      entityId: req.diaryId,
      optimistic: {
        id: nextTempId(),
        diaryId: req.diaryId,
        content: req.content,
        createUserId: currentUserId(),
        createTime: new Date().toISOString(),
      } as DiaryCommentDto,
    }),
  );
}
