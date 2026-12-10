import { describe, expect, it } from 'vitest';
import { mount } from '@vue/test-utils';
import NeumorphGlowButton from './NeumorphGlowButton.vue';

describe('NeumorphGlowButton', () => {
  it('使用带前缀的类名，避免与通用 .button/.span 冲突', () => {
    const w = mount(NeumorphGlowButton, { slots: { default: 'HOVER ME' } });
    expect(w.find('.uvi-ng-wrap').exists()).toBe(true);
    expect(w.find('.uvi-ng-btn').exists()).toBe(true);
    expect(w.find('.uvi-ng-label').text()).toBe('HOVER ME');
    expect(w.find('.uvi-ng-wrap').classes()).not.toContain('uvi-ng-wrap--block');
  });

  it('block 撑满容器，disabled 透传到原生按钮', () => {
    const w = mount(NeumorphGlowButton, {
      props: { block: true, disabled: true, type: 'submit' },
      slots: { default: '登 录' },
    });
    expect(w.find('.uvi-ng-wrap').classes()).toContain('uvi-ng-wrap--block');
    expect(w.find('button').attributes('type')).toBe('submit');
    expect(w.find('button').attributes('disabled')).toBeDefined();
  });

  it('点击向外发出 click 事件', async () => {
    const w = mount(NeumorphGlowButton, { slots: { default: 'OK' } });
    await w.find('button').trigger('click');
    expect(w.emitted('click')).toHaveLength(1);
  });
});
