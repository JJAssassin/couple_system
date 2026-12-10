import api from '@/utils/request';
import { fallbackList, rememberList } from '@/offline/cache';
import { buildOptimisticEntity, nextTempId } from '@/offline/optimistic';
import { withOfflineWrite } from '@/offline/offlineWrite';
import { cacheEntity, getCachedEntity, isNetworkError, removeCachedEntity } from '@/offline/queue';
import type { ApiResult, PagedResult, TodoDto, TodoReq } from '@/types';

export interface TodoIdReq { id: number; }
export interface TodoAssignReq { id: number; assigneeUserId?: number | null; }

type ListParams = { page?: number; pageSize?: number };

export async function listTodo(params: ListParams) {
  try {
    const { data } = await api.get('/todo/list', { params });
    return await rememberList('todo', (data as ApiResult<PagedResult<TodoDto>>).data);
  } catch (err) {
    if (!isNetworkError(err)) throw err;
    return fallbackList<TodoDto>('todo', params, err);
  }
}

export async function getTodo(id: number) {
  const { data } = await api.get(`/todo/${id}`);
  const result = (data as ApiResult<TodoDto>).data;
  void cacheEntity('todo', result);
  return result;
}

export async function createTodo(req: TodoReq) {
  return withOfflineWrite<TodoDto>(
    async () => {
      const { data } = await api.post('/todo/create', req);
      const result = (data as ApiResult<TodoDto>).data;
      void cacheEntity('todo', result);
      return result;
    },
    () => ({
      entity: 'todo',
      action: 'create',
      method: 'POST',
      url: '/todo/create',
      body: req,
      optimistic: buildOptimisticEntity('todo', 'create', req, { id: nextTempId() }) as TodoDto,
    }),
  );
}

export async function updateTodo(id: number, req: TodoReq) {
  return withOfflineWrite<TodoDto>(
    async () => {
      const { data } = await api.put('/todo/update', req, { params: { id } });
      const result = (data as ApiResult<TodoDto>).data;
      void cacheEntity('todo', result);
      return result;
    },
    async () => ({
      entity: 'todo',
      action: 'update',
      method: 'PUT',
      url: '/todo/update',
      params: { id },
      body: req,
      entityId: id,
      optimistic: buildOptimisticEntity('todo', 'update', req, {
        id,
        existing: await getCachedEntity<Record<string, unknown>>('todo', id),
      }) as TodoDto,
    }),
  );
}

export async function deleteTodo(id: number) {
  return withOfflineWrite<object>(
    async () => {
      const { data } = await api.delete('/todo/delete', { params: { id } });
      void removeCachedEntity('todo', id);
      return (data as ApiResult<object>).data;
    },
    () => ({
      entity: 'todo',
      action: 'delete',
      method: 'DELETE',
      url: '/todo/delete',
      params: { id },
      entityId: id,
      optimistic: { id },
    }),
  );
}

export async function toggleTodo(req: TodoIdReq) {
  return withOfflineWrite<TodoDto>(
    async () => {
      const { data } = await api.put('/todo/toggle', req);
      const result = (data as ApiResult<TodoDto>).data;
      void cacheEntity('todo', result);
      return result;
    },
    async () => ({
      entity: 'todo',
      action: 'toggle',
      method: 'PUT',
      url: '/todo/toggle',
      body: req,
      entityId: req.id,
      optimistic: buildOptimisticEntity('todo', 'toggle', req, {
        id: req.id,
        existing: await getCachedEntity<Record<string, unknown>>('todo', req.id),
      }) as TodoDto,
    }),
  );
}

export async function assignTodo(req: TodoAssignReq) {
  return withOfflineWrite<TodoDto>(
    async () => {
      const { data } = await api.put('/todo/assign', req);
      const result = (data as ApiResult<TodoDto>).data;
      void cacheEntity('todo', result);
      return result;
    },
    async () => ({
      entity: 'todo',
      action: 'update',
      method: 'PUT',
      url: '/todo/assign',
      body: req,
      entityId: req.id,
      optimistic: buildOptimisticEntity('todo', 'update', req, {
        id: req.id,
        existing: await getCachedEntity<Record<string, unknown>>('todo', req.id),
      }) as TodoDto,
    }),
  );
}

// 拖拽排序：传入当前分组（未完成/已完成）的完整有序 id 列表，后端按索引重写 SortOrder
export async function reorderTodos(ids: number[]) {
  return withOfflineWrite<object>(
    async () => {
      const { data } = await api.post('/todo/reorder', { ids });
      return (data as ApiResult<object>).data;
    },
    () => ({
      entity: 'todo',
      action: 'reorder',
      method: 'POST',
      url: '/todo/reorder',
      body: { ids },
      optimistic: { ids, success: true },
    }),
  );
}
