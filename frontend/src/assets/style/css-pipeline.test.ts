/**
 * 构建管线「声明静默丢失」防回归测试
 * =====================================================================
 * 本项目已被这类缺陷咬到三次 —— 共同特征：源码看着完全正确、构建产物错了、
 * 而且构建过程没有任何警告：
 *
 *   1. `:global(X) Y` 的后代选择器被 @vue/compiler-sfc 丢弃，声明错挂到 X 上
 *      （曾导致暗色整页 opacity:.85、开「减少动效」连 html 都 display:none）
 *   2. 标准属性 + `-webkit-` 同值双写被 Lightning CSS 去重时留错方向
 *      （曾导致全站 backdrop-filter 只剩 -webkit-，玻璃模糊静默失效）
 *   3. 裸 `env(safe-area-inset-*)` 被 esbuild 压缩整条丢弃
 *      （须写成 `calc(0px + env(...))`）
 *
 * 这里做源码级静态检查，在 `npm test` 时就把这三类写法拦住。
 * 产物级断言（构建后扫 dist）见 D:\Item\cap\workbuddy\_diag\assert_built_css*.py。
 */
import { describe, expect, it } from 'vitest';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const SRC = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');

/** 递归收集参与样式检查的源文件（排除测试自身） */
function collect(dir: string, out: string[] = []): string[] {
  for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
    const p = path.join(dir, e.name);
    if (e.isDirectory()) {
      if (e.name !== 'node_modules') collect(p, out);
    } else if (/\.(vue|css)$/.test(e.name)) {
      out.push(p);
    }
  }
  return out;
}

/** 取出文件里所有 CSS 文本（.css 全文；.vue 取 <style> 内容） */
function styleTexts(file: string): { text: string; offset: number }[] {
  const raw = fs.readFileSync(file, 'utf-8');
  if (file.endsWith('.css')) return [{ text: raw, offset: 0 }];
  const out: { text: string; offset: number }[] = [];
  const re = /<style[^>]*>([\s\S]*?)<\/style>/g;
  let m: RegExpExecArray | null;
  while ((m = re.exec(raw))) out.push({ text: m[1], offset: m.index + m[0].indexOf(m[1]) });
  return out;
}

/** 去掉注释，避免注释里的示例写法被误判 */
function stripComments(css: string): string {
  return css.replace(/\/\*[\s\S]*?\*\//g, (s) => s.replace(/[^\n]/g, ' '));
}

/** 解析出顶层规则（正确处理嵌套） */
function rules(css: string): { sel: string; body: string; at: number }[] {
  const out: { sel: string; body: string; at: number }[] = [];
  let i = 0;
  while (i < css.length) {
    const open = css.indexOf('{', i);
    if (open === -1) break;
    const sel = css.slice(i, open);
    let depth = 1;
    let j = open + 1;
    while (j < css.length && depth) {
      if (css[j] === '{') depth++;
      else if (css[j] === '}') depth--;
      j++;
    }
    out.push({ sel, body: css.slice(open + 1, j - 1), at: i });
    i = j;
  }
  return out;
}

/** 按顶层逗号拆分选择器列表 */
function splitTopLevel(sel: string): string[] {
  const parts: string[] = [];
  let depth = 0;
  let cur = '';
  for (const ch of sel) {
    if (ch === '(') depth++;
    else if (ch === ')') depth--;
    if (ch === ',' && depth === 0) {
      parts.push(cur);
      cur = '';
    } else cur += ch;
  }
  parts.push(cur);
  return parts.map((s) => s.trim()).filter(Boolean);
}

const FILES = collect(SRC);

/** 行号（便于定位） */
function lineOf(text: string, idx: number): number {
  return text.slice(0, idx).split('\n').length;
}

/** 判断某个位置是否落在某个 calc(...) 之内 */
function insideCalc(css: string, idx: number): boolean {
  let depth = 0;
  for (let i = idx - 1; i >= 0; i--) {
    const ch = css[i];
    if (ch === ')') depth++;
    else if (ch === '(') {
      if (depth === 0) return /calc$/.test(css.slice(Math.max(0, i - 8), i).trimEnd());
      depth--;
    }
  }
  return false;
}

describe('构建管线防回归：声明静默丢失', () => {
  it('扫描范围正确（能找到源文件）', () => {
    expect(FILES.length).toBeGreaterThan(30);
  });

  it('① 不允许 `:global(X) 后代` —— 后代必须写在括号内', () => {
    const bad: string[] = [];
    for (const file of FILES) {
      for (const { text: raw } of styleTexts(file)) {
        const css = stripComments(raw);
        for (const r of rules(css)) {
          for (const branch of splitTopLevel(r.sel)) {
            if (!branch.startsWith(':global(')) continue; // 分支以 :global( 开头才受此规则约束
            const close = branch.indexOf(')');
            if (close === -1) continue;
            const rest = branch.slice(close + 1).trim();
            if (rest) {
              bad.push(`${path.relative(SRC, file)}:${lineOf(raw, r.at)}  \`${branch}\``);
            }
          }
        }
      }
    }
    expect(bad, `以下选择器以 :global( 开头却把后代留在了括号外（后代会被编译器丢弃）：\n${bad.join('\n')}`).toEqual([]);
  });

  it('② 不允许「标准属性在前、-webkit- 前缀在后」的同块双写', () => {
    const bad: string[] = [];
    const declRe = /(?:^|[;{\n])\s*(-?-webkit-)?([a-z-]+)\s*:\s*([^;{}]+)/g;
    for (const file of FILES) {
      for (const { text: raw } of styleTexts(file)) {
        const css = stripComments(raw);
        for (const r of rules(css)) {
          const seen: Record<string, { idx: number; prefixed: boolean; val: string }> = {};
          const body = r.body;
          let m: RegExpExecArray | null;
          declRe.lastIndex = 0;
          while ((m = declRe.exec(body))) {
            const prefixed = m[1] === '-webkit-';
            const prop = m[2];
            const val = m[3].trim();
            const prev = seen[prop];
            if (prev && prev.prefixed !== prefixed && prev.val === val) {
              if (!prefixed && prev.prefixed) {
                // 前缀在前、标准在后 —— 正确顺序
              } else if (prefixed && !prev.prefixed) {
                bad.push(
                  `${path.relative(SRC, file)}:${lineOf(raw, r.at)}  \`${splitTopLevel(r.sel)[0] || '(块)'}\` 里 ` +
                    `\`${prop}\` 写在 \`-webkit-${prop}\` 前面 —— 压缩器会保留后者、丢掉标准属性`
                );
              }
            }
            seen[prop] = { idx: m.index, prefixed, val };
          }
        }
      }
    }
    expect(bad, `以下位置会被构建管线吃掉标准属性：\n${bad.join('\n')}`).toEqual([]);
  });

  it('③ 裸 env(safe-area-inset-*) 必须包在 calc() 里', () => {
    const bad: string[] = [];
    for (const file of FILES) {
      for (const { text: raw } of styleTexts(file)) {
        const css = stripComments(raw);
        const re = /env\(\s*safe-area-inset-/g;
        let m: RegExpExecArray | null;
        while ((m = re.exec(css))) {
          if (!insideCalc(css, m.index)) {
            bad.push(`${path.relative(SRC, file)}:${lineOf(raw, m.index)}  ${
              raw.slice(Math.max(0, m.index - 40), m.index + 30).replace(/\s+/g, ' ').trim()
            }`);
          }
        }
      }
    }
    expect(bad, `以下 env() 会被 esbuild 压缩时整条丢弃（改用 calc(0px + env(...))）：\n${bad.join('\n')}`).toEqual([]);
  });
});
