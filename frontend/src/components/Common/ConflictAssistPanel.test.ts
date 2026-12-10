import { describe, it, expect, vi } from 'vitest';
import { mount, flushPromises } from '@vue/test-utils';
import { ref } from 'vue';

const assist = ref({
  conflictId: 1,
  crisisDetected: false,
  suggestion: '关于这件事，我当时有些失落，希望下次先听我说完。',
  ruleDraft: '有分歧时先说事实与感受。',
  usedAi: false,
  needsHumanConfirmation: true,
});

vi.mock('@/api/conflictAssist', () => ({
  getConflictAssist: vi.fn().mockImplementation(async () => assist.value),
  acceptConflictRuleDraft: vi.fn().mockResolvedValue(undefined),
}));

import ConflictAssistPanel from './ConflictAssistPanel.vue';

describe('ConflictAssistPanel', () => {
  it('生成草稿并明确标注需要人工确认', async () => {
    const w = mount(ConflictAssistPanel, { props: { conflictId: 1 } });
    await w.get('button').trigger('click');
    await flushPromises();
    expect(w.text()).toContain('沟通草稿');
    expect(w.text()).toContain('需你确认');
    expect(w.text()).toContain('不替代专业心理咨询');
    w.unmount();
  });

  it('命中高危信号时不展示草稿', async () => {
    assist.value = {
      conflictId: 1,
      crisisDetected: true,
      suggestion: '请先确保安全，并联系专业求助渠道。',
      ruleDraft: null,
      usedAi: false,
      needsHumanConfirmation: false,
    };
    const w = mount(ConflictAssistPanel, { props: { conflictId: 1 } });
    await w.get('button').trigger('click');
    await flushPromises();
    expect(w.text()).toContain('安全优先');
    expect(w.text()).not.toContain('需你确认');
    w.unmount();
  });
});
