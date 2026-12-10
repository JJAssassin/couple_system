import { describe, it, expect, vi } from 'vitest';
import { mount } from '@vue/test-utils';
import { flushPromises } from '@vue/test-utils';

vi.mock('@/api/memory', () => ({
  getOnThisDay: vi.fn().mockResolvedValue({
    title: '8月15日 · 一年前的今天',
    narrative: '那年的今天，你们一起记住了第一次看海。',
    usedAi: false,
    sourceCount: 1,
    sources: ['第一次看海'],
    suggestedSendHour: 20,
  }),
}));

import MemorySpotlight from './MemorySpotlight.vue';

describe('MemorySpotlight', () => {
  it('展示基于真实记录的确定性回忆', async () => {
    const w = mount(MemorySpotlight);
    await flushPromises();
    expect(w.text()).toContain('一年前的今天');
    expect(w.text()).toContain('第一次看海');
    expect(w.text()).toContain('记录直述');
    expect(w.text()).toContain('20:00');
    w.unmount();
  });
});
