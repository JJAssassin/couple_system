import { describe, it, expect, vi } from 'vitest';
import { mount, flushPromises } from '@vue/test-utils';

vi.mock('@/api/semanticSearch', () => ({
  semanticSearch: vi.fn().mockResolvedValue([
    {
      id: 1,
      module: 'diary',
      title: '第一次看海',
      snippet: '那天我们一起第一次看海',
      score: 0.8,
      occurredAt: '2026-08-15T00:00:00Z',
    },
  ]),
}));

import SemanticSearchPanel from './SemanticSearchPanel.vue';

describe('SemanticSearchPanel', () => {
  it('自然语言提问后展示来源与隐私说明', async () => {
    const w = mount(SemanticSearchPanel);
    await w.get('input[type=search]').setValue('第一次看海');
    await w.get('button').trigger('click');
    await flushPromises();
    expect(w.text()).toContain('第一次看海');
    expect(w.text()).toContain('日记');
    expect(w.text()).toContain('私密内容不会出现在搜索结果里');
    w.unmount();
  });
});
