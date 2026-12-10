import { describe, it, expect, vi } from 'vitest';
import { mount, flushPromises } from '@vue/test-utils';

vi.mock('@/api/relationshipHealth', () => ({
  getRelationshipHealth: vi.fn().mockResolvedValue({
    months: [
      { label: '2026-04', interactions: 2, diaryCount: 1, boardCount: 1, placeCount: 0, averageMood: 7, wishCompleted: 0, todoCompleted: 0, isTwoWay: true },
      { label: '2026-05', interactions: 5, diaryCount: 3, boardCount: 2, placeCount: 0, averageMood: 8, wishCompleted: 1, todoCompleted: 0, isTwoWay: true },
    ],
    moodCurve: [],
    trendText: '互动记录比上月更密集',
    highlights: [],
    totalInteractions: 7,
    twoWayMonths: 2,
  }),
}));

import HealthTrendPanel from './HealthTrendPanel.vue';

describe('HealthTrendPanel', () => {
  it('展示趋势并明确不打分不比较', async () => {
    const w = mount(HealthTrendPanel);
    await flushPromises();
    expect(w.text()).toContain('互动记录比上月更密集');
    expect(w.text()).toContain('不打分 · 不比较');
    expect(w.text()).toContain('7 次互动');
    expect(w.findAll('.hp-bar').length).toBe(2);
    w.unmount();
  });
});
