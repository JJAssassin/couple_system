#!/usr/bin/env node
/**
 * 视图层设计令牌 lint（审计 F-11）。
 *
 * 规则：`<style>` 中的 font-size / border-radius 不允许引入新的裸 px 值；
 * 应优先使用令牌（var(--font-*) / var(--radius-*)）或 calc/百分比。
 *
 * 存量违规记录在 design-token-baseline.json：只减不增。
 * - 新增违规 → 失败（阻断 CI）
 * - 修复违规后运行 `node scripts/check-design-tokens.mjs --update` 收敛基线
 *
 * 不引入额外依赖，Node 18+ 可直接运行。
 */
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const baselinePath = path.join(root, 'scripts', 'design-token-baseline.json');
const update = process.argv.includes('--update');

function walk(dir, out = []) {
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    if (entry.name === 'node_modules' || entry.name.startsWith('.')) continue;
    const full = path.join(dir, entry.name);
    if (entry.isDirectory()) walk(full, out);
    else if (entry.name.endsWith('.vue')) out.push(full);
  }
  return out;
}

function violationsIn(file) {
  const source = fs.readFileSync(file, 'utf8');
  const found = [];
  for (const style of source.matchAll(/<style[^>]*>([\s\S]*?)<\/style>/g)) {
    const body = style[1];
    for (const m of body.matchAll(/(?:^|[;{]\s*)(font-size|border-radius)\s*:\s*([^;}]+)/gm)) {
      const value = m[2].trim();
      if (!/\d+(?:\.\d+)?px\b/.test(value) || /var\(|calc\(|min\(|max\(/.test(value)) continue;
      // 跳过注释行。基线键不含行号：否则任何上方插入一行都会制造「假新增」，
      // 让「只减不增」失去意义；同一文件里同属性同值视为同一条存量违规。
      found.push(`${path.relative(root, file).replace(/\\/g, '/')}|${m[1]}|${value}`);
    }
  }
  return found;
}

const files = walk(path.join(root, 'src'));
const current = files.flatMap(violationsIn);
const baseline = fs.existsSync(baselinePath)
  ? JSON.parse(fs.readFileSync(baselinePath, 'utf8'))
  : { version: 1, violations: [] };
const known = new Set(baseline.violations);

if (update) {
  fs.writeFileSync(baselinePath, JSON.stringify({ version: 1, violations: [...current].sort() }, null, 2) + '\n');
  console.log(`基线已更新：${current.length} 条存量违规。`);
  process.exit(0);
}

const added = current.filter((v) => !known.has(v));
const fixed = [...known].filter((v) => !current.includes(v));

if (added.length) {
  console.error(`设计令牌 lint 失败：新增 ${added.length} 处裸 px（font-size / border-radius）：`);
  added.forEach((v) => console.error(`  ${v}`));
  console.error('\n请改用 var(--font-* / --radius-*) 或 calc()，确有必要时先更新基线。');
  process.exit(1);
}

console.log(`设计令牌 lint 通过：${current.length} 处存量违规（基线 ${known.size} 条）${fixed.length ? `，其中 ${fixed.length} 条已修复，可运行 --update 收敛` : ''}。`);
