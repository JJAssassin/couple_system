/**
 * 滚动容器上内边距令牌 · 吸顶落点防回归
 * =====================================================================
 * 现象：时间轴向下滚动时，年份标签（"2025"）没有贴到内容区最顶层，
 * 上方始终留出 92px 露出正在滚出的卡片内容。
 *
 * 根因（实测，非读码推断）：真正的滚动容器是 main.content（不是 window），
 * 而 **Chrome 对 position:sticky 的约束基准是滚动容器的内容盒**（padding 之后），
 * 不是 padding 盒 —— 实测映射关系为「粘住落点 = 内容区 padding-top + 元素的 top」：
 *
 *     top: -32px → 落点 0      top: 0 → 落点 32
 *     top: 16px  → 落点 48     top: 60px → 落点 92   ← 旧写法
 *
 * 旧代码把 top 写死 60px（内容是「窗口滚动 + fixed 顶栏」时代的旧账），
 * 在现有布局下等于让标签悬在顶栏下沿 92px 处。
 *
 * 修复：把内容区上内边距抽成令牌 --content-pad-top（桌面 32 / 窄屏 20），
 * 吸顶元素用 top: calc(-1 * var(--content-pad-top)) 抵消这一层，
 * 落点回到 0，且窄屏自动跟随（20 → -20），不需要第二个魔法数字。
 *
 * 附带修掉的暗色缺陷：.tl-year 原写 background: var(--color-bg, #fff)，
 * 而 --color-bg 全工程从未定义 ⇒ 暗色模式下恒为纯白底 + 浅色字，
 * 实测对比度 1.16:1（等同于看不见）。故本测试同时审计该块的令牌引用。
 */
import { describe, expect, it } from 'vitest';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const SRC = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../..');
const read = (rel: string) => fs.readFileSync(path.join(SRC, rel), 'utf-8');

const GLOBAL_CSS = read('assets/style/global.css');
const SHELL = read('components/layout/AppShell.vue');
const TIMELINE = read('views/Timeline/Index.vue');

/** 取出某个选择器的声明块（不含嵌套的 media 外层）。 */
function blockOf(src: string, selector: string, from = 0): string {
  const i = src.indexOf(selector, from);
  if (i < 0) throw new Error(`未找到选择器 ${selector}`);
  const s = src.indexOf('{', i);
  const e = src.indexOf('}', s);
  return src.slice(s + 1, e);
}

/** 审计任何 CSS 文本前必须先剥离注释 —— 本工程习惯在注释里粘旧代码原文
    （"原先写死 top: 60px"），不剥离的话断言会被注释里的示例文本污染：
    既可能误报（把注释当声明），也可能漏报（注释里的 fallback 掩盖缺失令牌）。 */
function stripComments(css: string): string {
  return css.replace(/\/\*[\s\S]*?\*\//g, '');
}

/** 收集 global.css 中声明过的自定义属性名（:root / html.dark 都算）。 */
const DEFINED_TOKENS = new Set(
  [...GLOBAL_CSS.matchAll(/(--[a-z0-9-]+)\s*:/gi)].map((m) => m[1]),
);

/** 组件局部定义（如 .tl-chip 的 --chip-c）或由 JS 注入的令牌，不属于全局令牌表。 */
const LOCAL_OK = new Set(['--chip-c', '--module-accent', '--brand-mt']);

function unresolvedTokens(cssBlock: string): string[] {
  const refs = [...cssBlock.matchAll(/var\(\s*(--[a-z0-9-]+)/gi)].map((m) => m[1]);
  return [...new Set(refs.filter((r) => !DEFINED_TOKENS.has(r) && !LOCAL_OK.has(r)))];
}

const TL_YEAR = stripComments(blockOf(TIMELINE, '.tl-year {'));
const CONTENT_BLOCKS = [...SHELL.matchAll(/\.content\s*\{([^}]*)\}/g)]
  .map((m) => stripComments(m[1]));

describe('内容区上内边距令牌（吸顶落点的唯一出口）', () => {
  it('global.css 定义 --content-pad-top，桌面 32px / 窄屏 20px', () => {
    expect(GLOBAL_CSS).toMatch(/--content-pad-top:\s*32px/);
    expect(GLOBAL_CSS).toMatch(
      /@media\s*\(max-width:\s*767px\)\s*\{\s*:root\s*\{\s*--content-pad-top:\s*20px/,
    );
  });

  it('窄屏断点与 AppShell 的 .content 媒体查询一致（767px）', () => {
    const shellBreakpoints = [...SHELL.matchAll(/@media\s*\(max-width:\s*(\d+)px\)/g)].map((m) => m[1]);
    expect(shellBreakpoints).toContain('767');
    expect(GLOBAL_CSS).toMatch(/@media\s*\(max-width:\s*767px\)/);
  });

  it('AppShell 的 .content 上内边距走令牌（桌面 + 窄屏两处均无魔法数字）', () => {
    const withPadding = CONTENT_BLOCKS.filter((b) => /padding/.test(b));
    expect(withPadding.length).toBeGreaterThanOrEqual(2);
    for (const b of withPadding) {
      // 简写或 padding-top 的**顶部值**必须引用令牌
      expect(b).toMatch(/padding(-top)?\s*:[^;]*var\(--content-pad-top/);
    }
  });

  it('年份标签用负令牌抵消内容区上内边距，不再写死纵向偏移', () => {
    expect(TL_YEAR).toMatch(/position:\s*sticky/);
    expect(TL_YEAR).toMatch(/top:\s*calc\(\s*-1\s*\*\s*var\(--content-pad-top/);
    // 防回归：不得再出现 top: 60px 这类魔法数字
    expect(TL_YEAR).not.toMatch(/top:\s*-?\d+(\.\d+)?px/);
  });

  it('年份标签引用的令牌都真实存在（--color-bg 从未定义 ⇒ 暗色退化成纯白）', () => {
    expect(unresolvedTokens(TL_YEAR)).toEqual([]);
    // 它必须是不透明同主题表面色：粘住时得盖住从下方滚过的卡片
    expect(TL_YEAR).toMatch(/background:\s*var\(--color-surface\)/);
  });

  it('判别力自证：旧写法会被本测试判为不合规', () => {
    const legacy = '.tl-year { position: sticky; top: 60px; z-index: 5; background: var(--color-bg, #fff); }';
    expect(legacy).not.toMatch(/top:\s*calc\(\s*-1\s*\*\s*var\(--content-pad-top/);
    expect(legacy).toMatch(/top:\s*-?\d+(\.\d+)?px/);
    expect(unresolvedTokens(legacy)).toEqual(['--color-bg']);
  });
});
