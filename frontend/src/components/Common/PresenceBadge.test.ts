import { describe, it, expect, vi } from 'vitest';
import { mount } from '@vue/test-utils';
import { ref } from 'vue';

const mockState = ref<'online' | 'away' | 'busy' | 'offline'>('online');
const mockTyping = ref<string | null>(null);

vi.mock('@/composables/useRealtime', () => ({
  useRealtime: () => ({ partnerState: mockState, partnerTypingIn: mockTyping }),
}));

import PresenceBadge from '@/components/Common/PresenceBadge.vue';

describe('PresenceBadge', () => {
  it('展示在线状态与输入中提示', async () => {
    mockState.value = 'online';
    mockTyping.value = 'diary';
    const w = mount(PresenceBadge);
    expect(w.text()).toContain('TA 在线');
    expect(w.text()).toContain('正在写日记');
    expect(w.classes()).toContain('is-online');
    w.unmount();
  });

  it('忙碌状态切换样式且无输入提示', async () => {
    mockState.value = 'busy';
    mockTyping.value = null;
    const w = mount(PresenceBadge);
    expect(w.text()).toContain('TA 忙碌中');
    expect(w.classes()).toContain('is-busy');
    expect(w.text()).not.toContain('正在输入');
    w.unmount();
  });
});
