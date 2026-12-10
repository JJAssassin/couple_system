/**
 * 数据页「我们的痕迹」卡片主次 · 防回归测试（路线图第 07 项）
 * =====================================================================
 * 审查报告指出：9 张完全同形的统计卡平铺，没有主次 —— 反廉价清单里的
 * 「identical card grid」。实测改造前：尺寸取值种类 = 1（全 171×96）、
 * 字号取值种类 = 1（全 24px）、颜色取值种类 = 1，且 9 = 4+4+1，
 * 最后一张孤零零落在行尾。
 *
 * 改造：3 组 × 3 张（记录 / 一起做 / 心动），用不等宽轨道
 * （1.55fr 1fr 1fr）让「宽度编码重要性」，每组首张为主卡
 * （更大数字 + 品牌微光底 + 左侧渐变色条）。9 = 3×3 整除，消除行尾孤卡。
 *
 * 顺带修：记账卡片的收支色此前硬编码 Tailwind 默认绿/红
 * （#16a34a / #dc2626），改走品牌语义令牌。
 */
import { describe, expect, it } from 'vitest';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const FILE = path.resolve(path.dirname(fileURLToPath(import.meta.url)), 'Index.vue');
const raw = fs.readFileSync(FILE, 'utf-8');
const tpl = raw.slice(0, raw.indexOf('<script'));
const style = raw.slice(raw.indexOf('<style'));

/** 切出「我们的痕迹」区模板（到下一处 .cards 容器为止） */
function tracesTpl(): string {
  const start = tpl.indexOf('class="cards traces"');
  expect(start, '未找到 .cards.traces 容器').toBeGreaterThan(-1);
  const end = tpl.indexOf('class="cards"', start + 20);
  return tpl.slice(start, end === -1 ? undefined : end);
}

describe('数据页「我们的痕迹」卡片主次（第 07 项）', () => {
  it('9 张卡分成 3 组 × 3 张，每组首张是主卡', () => {
    const block = tracesTpl();
    const cards = block.match(/class="card[ "]/g) ?? [];
    const keys = block.match(/class="card is-key/g) ?? [];
    expect(cards.length, '痕迹区应恰好 9 张卡').toBe(9);
    expect(keys.length, '应有且仅有 3 张主卡（每组一张）').toBe(3);
  });

  it('9 个指标一个都没丢', () => {
    const block = tracesTpl();
    for (const label of [
      '篇日记', '张照片', '条留言', '愿望达成', '次约会成行',
      '件待办完成', '轮默契问答', '个小确幸足迹', '次矛盾已和解',
    ]) {
      expect(block, `指标「${label}」丢失`).toContain(label);
    }
  });

  it('用不等宽轨道让宽度编码重要性，主卡数字大于次卡', () => {
    expect(style).toMatch(
      /\.cards\.traces\s*\{\s*grid-template-columns:\s*1\.55fr 1fr 1fr\s*;/,
    );
    const key = style.match(/\.traces \.is-key \.num\s*\{\s*font-size:\s*(\d+)px/);
    const plain = style.match(/\.traces \.num\s*\{\s*font-size:\s*(\d+)px/);
    expect(key, '主卡字号规则缺失').toBeTruthy();
    expect(plain, '次卡字号规则缺失').toBeTruthy();
    expect(Number(key![1])).toBeGreaterThan(Number(plain![1]));
    // 主卡需有区别于次卡的材质（品牌微光底 + 左侧色条）
    expect(style).toMatch(/\.traces \.is-key\s*\{[^}]*linear-gradient/);
    expect(style).toMatch(/\.traces \.is-key::before\s*\{/);
  });

  it('窄屏下主卡独占整行，组内主次关系不丢', () => {
    expect(style).toMatch(
      /@media \(max-width: 767px\)[\s\S]*?\.cards\.traces\s*\{\s*grid-template-columns:\s*1fr 1fr/,
    );
    expect(style).toMatch(
      /\.traces \.is-key\s*\{\s*grid-column:\s*1 \/ -1/,
    );
  });

  it('收支语义色走令牌，不再硬编码 Tailwind 默认色', () => {
    expect(style).not.toMatch(/#16a34a|#dc2626/i);
    expect(style).toMatch(/\.num\.inc\s*\{\s*color:\s*var\(--color-income-deep\)/);
    expect(style).toMatch(/\.num\.exp\s*\{\s*color:\s*var\(--color-expend\)/);
  });
});
