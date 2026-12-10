import api from '@/utils/request';
import type { ApiResult } from '@/types';

export interface SearchHit {
  id: number;
  module: string;
  title: string;
  snippet: string;
  score: number;
  occurredAt: string;
}

export async function semanticSearch(q: string, top = 8): Promise<SearchHit[]> {
  const { data } = await api.get<ApiResult<SearchHit[]>>('/search/semantic', { params: { q, top } });
  return data.data;
}
