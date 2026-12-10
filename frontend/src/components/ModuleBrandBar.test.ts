// @vitest-environment jsdom
/**
 * ModuleBrandBar 模块品牌条测试
 */
import { describe, it, expect } from 'vitest';
import { mount } from '@vue/test-utils';
import ModuleBrandBar from './ModuleBrandBar.vue';
import IndLed from '@/components/industrial/IndLed.vue';

describe('ModuleBrandBar', () => {
  it('渲染图标、标题与状态药丸', () => {
    const w = mount(ModuleBrandBar, {
      props: { icon: 'module_album', label: 'ALBUM · 双人相册', alt: '相册', status: '已同步' },
    });
    expect(w.find('.brand').exists()).toBe(true);
    expect(w.find('.brand').classes()).toContain('glass-panel');
    expect(w.find('h1.ind-label').text()).toBe('ALBUM · 双人相册');
    expect(w.find('.brand-status').exists()).toBe(true);
    expect(w.find('.brand-status').text()).toContain('已同步');
    expect(w.findComponent(IndLed).exists()).toBe(true);
    const icon = w.find('.brand-icon');
    expect(icon.exists()).toBe(true);
    expect(icon.attributes('alt')).toBe('相册');
    w.unmount();
  });

  it('statusPill=false 渲染裸状态（无药丸类）', () => {
    const w = mount(ModuleBrandBar, {
      props: { icon: 'module_conflict', label: 'CONFLICT · 矛盾复盘', status: '记录中', statusPill: false },
    });
    expect(w.find('.brand-status').exists()).toBe(false);
    expect(w.find('.brand-status-plain').exists()).toBe(true);
    expect(w.find('.brand-status-plain').text()).toContain('记录中');
    w.unmount();
  });

  it('compact 开关只影响根类名（窄屏规则由 CSS 控制）', () => {
    const on = mount(ModuleBrandBar, { props: { icon: 'module_todo', label: 'TODO · 待办清单', compact: true } });
    expect(on.find('.brand').classes()).toContain('compact');
    on.unmount();
    const off = mount(ModuleBrandBar, { props: { icon: 'module_todo', label: 'TODO · 待办清单' } });
    expect(off.find('.brand').classes()).not.toContain('compact');
    off.unmount();
  });

  it('labelPlain=true 时标题回落全局 .ind-label（无 label-plain 例外类之外样式）', () => {
    const w = mount(ModuleBrandBar, {
      props: { icon: 'module_quiz', label: 'QUIZ · 默契问答', labelPlain: true },
    });
    expect(w.find('h1.ind-label').classes()).toContain('label-plain');
    w.unmount();
    const w2 = mount(ModuleBrandBar, { props: { icon: 'module_home', label: 'HOME · 首页' } });
    expect(w2.find('h1.ind-label').classes()).not.toContain('label-plain');
    w2.unmount();
  });

  it('默认状态文案为「已同步」', () => {
    const w = mount(ModuleBrandBar, { props: { icon: 'module_wish', label: 'WISH · 愿望清单' } });
    expect(w.find('.brand-status').text()).toContain('已同步');
    w.unmount();
  });
});
