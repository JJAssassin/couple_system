import api from '@/utils/request';
import type { ApiResult } from '@/types';

export interface CollabSnapshot {
  version: string;
  fields: Record<string, unknown>;
}

export interface CollabConflict extends CollabSnapshot {
  message: string;
}

/** 阶段二 3.2：读取带版本号的字段快照。 */
export async function getCollabSnapshot(module: string, id: number): Promise<CollabSnapshot> {
  const { data } = await api.get<ApiResult<CollabSnapshot>>(`/collab/${module}/${id}`);
  return data.data;
}

/** 阶段二 3.2：按版本号条件写入；409 时返回服务端最新快照供字段级合并。 */
export async function updateCollabFields(
  module: string,
  id: number,
  version: string,
  fields: Record<string, unknown>,
): Promise<CollabSnapshot> {
  const { data } = await api.put<ApiResult<CollabSnapshot>>(`/collab/${module}/${id}`, { version, fields });
  return data.data;
}

export function isCollabConflict(err: unknown): err is { response: { status: number; data: ApiResult<CollabSnapshot> } } {
  const status = (err as { response?: { status?: number } } | undefined)?.response?.status;
  return status === 409;
}
