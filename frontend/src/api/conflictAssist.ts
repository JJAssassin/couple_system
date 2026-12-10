import api from '@/utils/request';
import type { ApiResult } from '@/types';

export interface ConflictAssist {
  conflictId: number;
  crisisDetected: boolean;
  suggestion: string;
  ruleDraft: string | null;
  usedAi: boolean;
  needsHumanConfirmation: boolean;
}

export interface ConflictPattern {
  total: number;
  resolved: number;
  averageReconcileHours: number;
  monthly: { label: string; count: number }[];
  topTriggers: string[];
}

export async function getConflictAssist(id: number): Promise<ConflictAssist> {
  const { data } = await api.get<ApiResult<ConflictAssist>>(`/conflict/assist/${id}`);
  return data.data;
}

export async function getConflictPatterns(): Promise<ConflictPattern> {
  const { data } = await api.get<ApiResult<ConflictPattern>>('/conflict/assist/patterns');
  return data.data;
}

export async function acceptConflictRuleDraft(id: number, draft: string): Promise<void> {
  await api.post(`/conflict/assist/${id}/accept`, { draft });
}
