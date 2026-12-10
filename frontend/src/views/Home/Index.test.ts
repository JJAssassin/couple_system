/**
 * 首页 Hero 氛围层收敛 · 防回归测试（路线图第 07 项）
 * =====================================================================
 * 审查报告指出：Hero 上叠了 3 层氛围动效（Aurora 极光 + 光斑 blob +
 * FloatingHearts 飘心）互相抢戏，违反「一次只让一个元素抢戏」。
 *
 * 实测依据（document.getAnimations + 逐层消融像素差）：
 *   Hero 区内 21 个并发动画（14 飘心 + 4 Aurora 光斑 + 1 hero-blob + 1 sheen + 1 心跳）
 *   aurora 视觉贡献 90.45% / 平均色差 14.647
 *   blob   视觉贡献 10.59% / 平均色差  3.025   ← 与 Aurora 同为「模糊光斑漂浮」，纯冗余
 *   hearts 视觉贡献  1.02% / 平均色差  1.341   ← 占比低但语义独特（唯一的情感符号层）
 * ⇒ 删 hero-blob，氛围层收敛为「底光 + 情感符号」两层。
 *
 * 同时落实审查报告判断项 ①：渐变大字只属于数字主角，问候语改回纯色。
 */
import { describe, expect, it } from 'vitest';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const FILE = path.resolve(path.dirname(fileURLToPath(import.meta.url)), 'Index.vue');
const raw = fs.readFileSync(FILE, 'utf-8');
const tpl = raw.slice(0, raw.indexOf('<script'));
const script = raw.slice(raw.indexOf('<script'), raw.indexOf('<style'));
const style = raw.slice(raw.indexOf('<style'));

describe('首页 Hero 氛围层（第 07 项）', () => {
  it('氛围层收敛为两层：Aurora 底光 + 飘心，且删净了重复的第二层光斑', () => {
    expect(tpl).toContain('<AuroraBackdrop class="hero-aurora" />');
    expect(tpl).toContain('<FloatingHearts class="hero-hearts" />');
    // DOM 与样式表两侧都不该再有 hero-blob
    expect(tpl).not.toContain('class="hero-blob"');
    expect(style).not.toContain('.hero-blob');
    expect(style).not.toContain('blob-drift');
    // z-index 选择器也必须同步更新，否则会留下悬空类名
    expect(style).not.toMatch(/\.hero > :not\([^)]*\):not\(\.hero-blob\)/);
  });

  it('问候语直出纯色 h1，不再是渐变大字', () => {
    expect(tpl).toContain('<h1 class="hero-greet">');
    expect(script).not.toContain('GradientText');
    const rule = style.match(/\.hero-greet\s*\{[^}]*\}/);
    expect(rule, '.hero-greet 规则缺失').toBeTruthy();
    expect(rule![0]).toContain('color: var(--color-ink)');
    // 直出 h1 必须显式归零默认外边距，否则会撑开 Hero 间距
    expect(rule![0]).toMatch(/margin:\s*0/);
    // 行高也必须显式声明：GradientText 内部是 line-height:1.2，
    // 直出后若走浏览器默认，Hero 会整体高 2px 并把下方内容一起顶下去
    expect(rule![0]).toContain('line-height: 1.2');
  });

  it('数字主角的渐变被保留（没把渐变一并删掉）', () => {
    const days = style.match(/\.hero-days\s*\{[^}]*\}/);
    expect(days, '.hero-days 规则缺失').toBeTruthy();
    expect(days![0]).toContain('background-clip: text');
    expect(days![0]).toContain('linear-gradient');
  });
});
