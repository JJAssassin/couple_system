/**
 * 海报色板（posterPalette）一致性 + 可读性回归测试
 * =====================================================================
 * 海报是「导出成图」的独立画布，历史上 6 个组件各自硬编码 ~100 种色值，
 * 走出了三套互相脱节的中性色系。收敛到 posterPalette 之后，需要守住三件事：
 *
 *   1. **命名契约**：每个令牌都能映射成 `--po-kebab` 变量名，无遗漏 / 无重名；
 *   2. **引用完整性**：海报源码里出现的每个 `var(--po-*)` 都能在色板里找到定义
 *      —— 这是防漂移的主防线。写错一个名字不会有任何构建警告，只会静默失效
 *      （渲染成父级继承色），所以必须由测试拦。
 *   3. **可读性**：纸底上的墨色必须满足 WCAG 对比度，换色不得把文字改糊。
 */
import { describe, expect, it } from 'vitest';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { POSTER, POSTER_VAR_NAMES, posterVars, installPosterVars } from './posterPalette';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const POSTER_DIR = path.resolve(HERE, '..', '..', 'components', 'Common');
const POSTER_FILES = [
  'AnniversaryPoster.vue',
  'CoupleSummaryPoster.vue',
  'ExpensePoster.vue',
  'MilestonePoster.vue',
  'QuotePoster.vue',
  'YearPoster.vue',
];

// ── WCAG 2.x 相对亮度 / 对比度 ──────────────────────────────────────
function hexToRgb(hex: string): [number, number, number] {
  const h = hex.replace('#', '');
  const v = h.length === 3 ? h.split('').map((c) => c + c).join('') : h.slice(0, 6);
  return [parseInt(v.slice(0, 2), 16), parseInt(v.slice(2, 4), 16), parseInt(v.slice(4, 6), 16)];
}
function relLum(hex: string): number {
  const f = (c: number) => {
    const s = c / 255;
    return s <= 0.03928 ? s / 12.92 : Math.pow((s + 0.055) / 1.055, 2.4);
  };
  const [r, g, b] = hexToRgb(hex);
  return 0.2126 * f(r) + 0.7152 * f(g) + 0.0722 * f(b);
}
function contrast(a: string, b: string): number {
  const [hi, lo] = [relLum(a), relLum(b)].sort((x, y) => y - x);
  return (hi + 0.05) / (lo + 0.05);
}

describe('海报色板 · 结构', () => {
  it('每个令牌都映射为 --po-kebab 变量名，且无重复', () => {
    const keys = Object.keys(POSTER);
    expect(keys.length).toBeGreaterThan(15);
    for (const k of keys) {
      expect(k).toMatch(/^[a-z][a-zA-Z0-9]*$/);
    }
    expect(POSTER_VAR_NAMES.length).toBe(keys.length);
    expect(new Set(POSTER_VAR_NAMES).size).toBe(keys.length);
    for (const n of POSTER_VAR_NAMES) expect(n).toMatch(/^--po-[a-z0-9-]+$/);
  });

  it('posterVars 的值与 POSTER 逐条一致（无手抄漂移）', () => {
    for (const [k, v] of Object.entries(POSTER)) {
      const name = '--po-' + k.replace(/[A-Z]/g, (c) => '-' + c.toLowerCase());
      expect(posterVars[name]).toBe(v);
    }
  });

  it('所有色值均为合法 hex 或 rgba()', () => {
    for (const [k, v] of Object.entries(POSTER)) {
      expect(v, `令牌 ${k} 色值非法: ${v}`).toMatch(/^#[0-9a-fA-F]{6}$|^rgba?\([\d\s,.]+\)$/);
    }
  });
});

describe('海报色板 · 引用完整性（防漂移主防线）', () => {
  it('6 个海报源码里的每个 var(--po-*) 都能在色板中找到定义', () => {
    // ⚠️ 正则必须允许大写：CSS 自定义属性**区分大小写**，
    //    `var(--po-roseSoft)` 与 `var(--po-rose-soft)` 是两个不同的变量。
    //    曾因正则写成 `[a-z0-9-]+` 而漏检掉全部多词令牌（paperPure/roseSoft/ink2…），
    //    导致这些声明静默失效（渲染成透明）。这里同时强制 kebab 形式。
    const missing: string[] = [];
    const nonKebab: string[] = [];
    let total = 0;
    for (const f of POSTER_FILES) {
      const p = path.join(POSTER_DIR, f);
      if (!fs.existsSync(p)) continue;
      const raw = fs.readFileSync(p, 'utf-8');
      for (const m of raw.matchAll(/var\((--po-[A-Za-z0-9-]+)\)/g)) {
        total++;
        if (!POSTER_VAR_NAMES.includes(m[1])) missing.push(`${f}: ${m[1]}`);
        else if (m[1] !== m[1].toLowerCase()) nonKebab.push(`${f}: ${m[1]}`);
      }
    }
    expect(total, '未扫描到任何 --po-* 引用，测试可能失效').toBeGreaterThan(50);
    expect(missing, `以下引用在色板中不存在（注意大小写）:\n${missing.join('\n')}`).toEqual([]);
    expect(nonKebab, `变量引用必须用 kebab 形式:\n${nonKebab.join('\n')}`).toEqual([]);
  });

  it('html2canvas 的五张海报都把 posterVars 绑到了被克隆的元素上', () => {
    // 祖先变量在 html2canvas 克隆时会丢失（已实测），必须绑在 clone 目标或其内部。
    // AnniversaryPoster 走 Canvas 2D 绘制，无克隆步骤，只需组件根一处。
    for (const f of POSTER_FILES) {
      const p = path.join(POSTER_DIR, f);
      if (!fs.existsSync(p)) continue;
      const raw = fs.readFileSync(p, 'utf-8');
      const n = (raw.match(/:style="posterVars"/g) || []).length;
      expect(n, `${f} 缺少 :style="posterVars"`).toBeGreaterThanOrEqual(1);
      if (f !== 'ExpensePoster.vue' && f !== 'AnniversaryPoster.vue') {
        expect(n, `${f} 只注入了 ${n} 处，应为 2 处（根 + 克隆目标）`).toBeGreaterThanOrEqual(2);
      }
    }
  });

  it('海报源码不得再出现裸 hex 中性色（功能性色板除外）', () => {
    // 允许保留的：记账分类色盘（JS 数组里的功能性色）
    const ALLOW = new Set(['#ff9f6e', '#ffc46b', '#7ec8a4', '#6ba7d6', '#b48ad9', '#e584b4', '#8ec6c5', '#c9b26b', '#9aa5b1']);
    const offenders: string[] = [];
    for (const f of POSTER_FILES) {
      const p = path.join(POSTER_DIR, f);
      if (!fs.existsSync(p)) continue;
      const raw = fs.readFileSync(p, 'utf-8');
      const st = raw.indexOf('<style');
      const stylePart = st >= 0 ? raw.slice(st) : '';
      for (const m of stylePart.matchAll(/#[0-9a-fA-F]{3,8}\b/g)) {
        if (!ALLOW.has(m[0].toLowerCase())) offenders.push(`${f}: ${m[0]}`);
      }
    }
    expect(offenders, `海报样式里仍有裸色值:\n${offenders.join('\n')}`).toEqual([]);
  });
});

describe('海报色板 · 纸底可读性（WCAG）', () => {
  const paper = POSTER.paper;

  it('主墨 / 次墨达到 AA 正文（≥4.5:1）', () => {
    expect(contrast(POSTER.ink, paper)).toBeGreaterThanOrEqual(7); // 主墨按 AAA 要求
    expect(contrast(POSTER.ink2, paper)).toBeGreaterThanOrEqual(4.5);
    expect(contrast(POSTER.cocoa, paper)).toBeGreaterThanOrEqual(4.5);
  });

  it('强调数字用的玫瑰墨 / 收支色达到 AA 正文', () => {
    expect(contrast(POSTER.roseInk, paper)).toBeGreaterThanOrEqual(4.5);
    expect(contrast(POSTER.expense, paper)).toBeGreaterThanOrEqual(4.5);
    expect(contrast(POSTER.income, paper)).toBeGreaterThanOrEqual(4.5);
  });

  it('弱墨至少达到 AA 大字（≥3:1，仅用于小字元信息）', () => {
    expect(contrast(POSTER.ink3, paper)).toBeGreaterThanOrEqual(3);
  });

  it('玫瑰墨在卡面上仍可读（对比历史上不可读的浅玫瑰）', () => {
    expect(contrast(POSTER.roseInk, POSTER.paperPure)).toBeGreaterThanOrEqual(4.5);
    // 浅玫瑰只作装饰，不作为正文 —— 记录其实际值以便日后回归时察觉变化
    expect(contrast(POSTER.rose, paper)).toBeLessThan(3);
  });
});

describe('海报色板 · 注入', () => {
  it('installPosterVars 把全部变量写到目标元素上', () => {
    const el = document.createElement('div');
    installPosterVars(el);
    for (const n of POSTER_VAR_NAMES) {
      expect(el.style.getPropertyValue(n)).toBe(posterVars[n]);
    }
  });
});
