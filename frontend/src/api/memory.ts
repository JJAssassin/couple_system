import api from '@/utils/request';
import type { ApiResult } from '@/types';

export interface MemoryStory {
  title: string;
  narrative: string;
  usedAi: boolean;
  sourceCount: number;
  sources: string[];
  suggestedSendHour: number;
}

export async function getOnThisDay(): Promise<MemoryStory> {
  const { data } = await api.get<ApiResult<MemoryStory>>('/memory/on-this-day');
  return data.data;
}

export async function getMonthlyStory(year: number, month: number): Promise<MemoryStory> {
  const { data } = await api.get<ApiResult<MemoryStory>>('/memory/monthly', { params: { year, month } });
  return data.data;
}
