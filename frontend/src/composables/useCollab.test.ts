import { describe, it, expect, vi, beforeEach } from 'vitest';
import type { CollabSnapshot } from '@/api/collab';

const updateMock = vi.fn();
vi.mock('@/api/collab', () => ({
  updateCollabFields: (...args: unknown[]) => updateMock(...args),
  getCollabSnapshot: vi.fn(),
  isCollabConflict: (err: unknown) => (err as { response?: { status?: number } })?.response?.status === 409,
}));

import { saveWithConflictMerge } from './useCollab';

describe('saveWithConflictMerge', () => {
  beforeEach(() => {
    updateMock.mockReset();
  });

  it('版本未冲突时直接返回服务端快照', async () => {
    const snapshot: CollabSnapshot = { version: 'v2', fields: { title: '新标题' } };
    updateMock.mockResolvedValueOnce(snapshot);
    const result = await saveWithConflictMerge('diary', 1, { title: '旧' }, { title: '新标题' }, 'v1');
    expect(result.conflicts).toEqual([]);
    expect(result.snapshot).toBe(snapshot);
    expect(updateMock).toHaveBeenCalledTimes(1);
  });

  it('409 时合并非冲突字段并用新版本重试', async () => {
    const remote: CollabSnapshot = {
      version: 'v3',
      fields: { title: '对方改的', content: '共同正文' },
    };
    updateMock
      .mockRejectedValueOnce({ response: { status: 409, data: { data: remote } } })
      .mockResolvedValueOnce({ version: 'v4', fields: remote.fields });

    const result = await saveWithConflictMerge(
      'diary',
      1,
      { title: '旧', content: '共同正文' },
      { title: '我改的', content: '共同正文' },
      'v2',
    );

    expect(result.conflicts).toContain('title');
    expect(updateMock).toHaveBeenCalledTimes(2);
    expect(updateMock.mock.calls[1][2]).toBe('v3');
  });
});
