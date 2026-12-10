import api from '@/utils/request';
import type { ApiResult } from '@/types';

export interface HealthMonth {
  label: string;
  interactions: number;
  diaryCount: number;
  boardCount: number;
  placeCount: number;
  averageMood: number;
  wishCompleted: number;
  todoCompleted: number;
  isTwoWay: boolean;
}

export interface RelationshipHealth {
  months: HealthMonth[];
  moodCurve: { label: string; value: number }[];
  trendText: string;
  highlights: string[];
  totalInteractions: number;
  twoWayMonths: number;
}

export interface HealthReport {
  title: string;
  summary: string;
  highlights: string[];
}

export async function getRelationshipHealth(months = 6): Promise<RelationshipHealth> {
  const { data } = await api.get<ApiResult<RelationshipHealth>>('/health-relationship', { params: { months } });
  return data.data;
}

export async function getWeeklyHealth(): Promise<HealthReport> {
  const { data } = await api.get<ApiResult<HealthReport>>('/health-relationship/weekly');
  return data.data;
}
