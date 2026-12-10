// @vitest-environment jsdom
/**
 * ReverseImageBand 单元契约：
 *  - 两行反向滚动轨道各一份，且各自含两份无缝拷贝（.rev-seg ×2）。
 *  - 有图渲染 <img>，无图回退占位渐变块 .rev-ph。
 *  - 慢行时长 = 快行 / speedRatio（0.3X → 放大 ~3.33 倍）。
 *  - 装饰性重复内容对读屏隐藏（aria-hidden）。
 */
import { describe, it, expect } from 'vitest';
import { mount } from '@vue/test-utils';
import ReverseImageBand from './ReverseImageBand.vue';

describe('ReverseImageBand', () => {
  it('渲染两行反向滚动轨道（fast/slow），每行含两份无缝拷贝', () => {
    const w = mount(ReverseImageBand, { props: { images: ['/a.jpg', '/b.jpg', '/c.jpg'] } });
    expect(w.findAll('.rev-row')).toHaveLength(2);
    expect(w.find('.rev-track.fast').exists()).toBe(true);
    expect(w.find('.rev-track.slow').exists()).toBe(true);
    expect(w.findAll('.rev-track.fast .rev-seg')).toHaveLength(2);
    expect(w.findAll('.rev-track.slow .rev-seg')).toHaveLength(2);
  });

  it('有图渲染 img，无图回退占位渐变块', () => {
    const withImg = mount(ReverseImageBand, { props: { images: ['/a.jpg'] } });
    expect(withImg.find('.rev-track.fast .rev-item img').exists()).toBe(true);
    expect(withImg.find('.rev-ph').exists()).toBe(false);

    const empty = mount(ReverseImageBand, { props: { images: [] } });
    expect(empty.find('.rev-ph').exists()).toBe(true);
    expect(empty.find('.rev-track.fast .rev-item img').exists()).toBe(false);
  });

  it('慢行速度 = 快行 / 速度比（0.3X → 时长放大 ~3.33 倍）', () => {
    const w = mount(ReverseImageBand, { props: { durationFast: 32, speedRatio: 0.3 } });
    const slow = w.find('.rev-track.slow');
    expect(slow.attributes('style')).toContain('--rev-dur');
    expect(slow.attributes('style')).toContain('107s');
  });

  it('整体对读屏隐藏（aria-hidden）', () => {
    const w = mount(ReverseImageBand);
    expect(w.find('.rev-band').attributes('aria-hidden')).toBe('true');
  });
});
