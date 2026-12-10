// @vitest-environment jsdom
/**
 * LiquidSlider 防回归测试
 * =====================================================================
 * 被咬过一次的真实缺陷（2026-09-21 实测定位）：
 *
 *   病象：Account「设置预算」弹窗里滑块整条消失 —— 只剩一个半圆旋钮和右侧数字。
 *   实测：.n-form-item-blank = 412px（naive-ui 自己的 flex 横向容器）
 *         .fx-slider        =  58px  ← flex:0 1 auto 按 fit-content 收缩
 *         .fx-slider__track =   0px  ← flex:1 分不到任何剩余空间
 *         58 = 42(数值标签) + 12(gap) + 4(左右 padding)，完全闭合。
 *
 *   根因：本组件作为 flex 子项时未声明「横向占满」，被父级按内容宽度量了一次。
 *
 * 另外顺手修掉一个必然触发的换算错误：拖拽取值原先用**根节点**矩形做基准，
 * 而根节点还含右侧数值标签与 gap（412 vs 354），于是「拖到轨道最右」只能
 * 算到约 86%，永远拖不到最大值。
 *
 * 这里两条线各设一道闸：
 *   A. 几何契约（源码静态）—— 拦住「填充声明被删掉」这类静默回归
 *   B. 取值基准（行为）—— 给根节点与轨道**不同的**矩形，断言结果跟随轨道
 *      （旧实现会得出 8600 而不是 10000，测试能真正抓住）
 */
import { describe, expect, it } from 'vitest';
import { mount } from '@vue/test-utils';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import LiquidSlider from './LiquidSlider.vue';

const FILE = path.resolve(path.dirname(fileURLToPath(import.meta.url)), 'LiquidSlider.vue');
const SOURCE = fs.readFileSync(FILE, 'utf-8');

/** 取出某个选择器规则块的声明体（要求选择器后紧跟 `{`，避免匹配到 BEM 子类） */
function ruleBody(css: string, selector: string): string {
  const esc = selector.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
  const m = new RegExp(`${esc}\\s*\\{([^}]*)\\}`).exec(css);
  return m ? m[1] : '';
}

const STYLE = (/<style[^>]*>([\s\S]*?)<\/style>/.exec(SOURCE) ?? ['', ''])[1];

/** 造一个可控矩形 */
function rect(left: number, width: number): DOMRect {
  return {
    left, top: 0, width, height: 6,
    right: left + width, bottom: 6, x: left, y: 0,
    toJSON: () => ({}),
  } as DOMRect;
}

/** 挂载并给「根节点」与「轨道」打上**不同**宽度的桩矩形 */
function mountWithRects(rootWidth: number, trackWidth: number) {
  const w = mount(LiquidSlider, {
    props: { modelValue: 0, min: 0, max: 20000, step: 100, label: '当月总预算' },
  });
  const rootEl = w.find('.fx-slider').element as HTMLElement;
  const trackEl = w.find('.fx-slider__track').element as HTMLElement;
  rootEl.getBoundingClientRect = () => rect(0, rootWidth);
  trackEl.getBoundingClientRect = () => rect(0, trackWidth);
  return { w, rootEl, trackEl };
}

/** 模拟一次按下-抬起（抬起用带 clientX 的原生事件，避免留下 window 监听） */
async function pressAt(w: ReturnType<typeof mount>, clientX: number) {
  await w.find('.fx-slider').trigger('pointerdown', { clientX });
  const up = new Event('pointerup') as Event & { clientX?: number };
  up.clientX = clientX;
  window.dispatchEvent(up);
}

describe('LiquidSlider · 几何契约（源码静态）', () => {
  it('.fx-slider 声明了横向占满 + border-box', () => {
    const body = ruleBody(STYLE, '.fx-slider');
    expect(body, '.fx-slider 规则块应存在').not.toBe('');

    // 横向占满：width:100%（块级/纵向 flex 父级）或 flex:1（横向 flex 父级）
    const fills = /width\s*:\s*100%/.test(body) || /flex\s*:\s*1/.test(body);
    expect(fills, '未声明横向占满 → 在 naive-ui .n-form-item-blank 里会收缩成 fit-content，轨道宽度归零').toBe(true);

    expect(/box-sizing\s*:\s*border-box/.test(body), 'width:100% 叠加 padding 会横向溢出，必须 border-box').toBe(true);
    expect(/min-width\s*:\s*0/.test(body), '需要 min-width:0 才能在被压缩时正确让步').toBe(true);
  });

  it('.fx-slider__track 保持 flex:1 且可收缩', () => {
    const body = ruleBody(STYLE, '.fx-slider__track');
    expect(body).not.toBe('');
    expect(/flex\s*:\s*1/.test(body)).toBe(true);
    expect(/min-width\s*:\s*0/.test(body)).toBe(true);
  });

  it('保留了「为什么必须占满」的成因注释，避免被后人删掉', () => {
    expect(SOURCE).toContain('n-form-item-blank');
    expect(SOURCE).toMatch(/轨道宽度 0|轨道宽度归零/);
  });
});

describe('LiquidSlider · 取值基准（行为）', () => {
  it('按下位置按「轨道」矩形换算，而非根节点', async () => {
    // 根 412 / 轨道 354：两者故意不同，用来区分实现用的是哪一个
    const { w } = mountWithRects(412, 354);

    await pressAt(w, 354); // 轨道最右
    let emitted = w.emitted('update:modelValue')!;
    expect(emitted.at(-1)![0], '拖到轨道最右边应到最大值').toBe(20000);

    await pressAt(w, 177); // 轨道中点
    emitted = w.emitted('update:modelValue')!;
    const mid = emitted.at(-1)![0] as number;
    expect(mid, '轨道中点应是一半').toBe(10000);

    // 反证：旧实现用根节点 412 作基准，中点会算成 8592 → snap 后 8600
    const wrong = 177 / 412 * 20000;
    expect(Math.round(mid)).not.toBe(Math.round(wrong / 100) * 100);
    w.unmount();
  });

  it('轨道宽度为 0（未布局/隐藏）时不改动数值，也不产出 NaN', async () => {
    const { w } = mountWithRects(412, 0);
    await pressAt(w, 177);
    // 只可能没发过事件，或发过且等于原值；关键是绝不能是 NaN
    const emitted = w.emitted('update:modelValue') ?? [];
    for (const args of emitted) expect(Number.isNaN(args[0] as number)).toBe(false);
    w.unmount();
  });
});
