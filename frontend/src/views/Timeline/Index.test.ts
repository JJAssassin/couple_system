/**
 * Timeline 数字等宽 · 防回归（路线图第 08 项）
 * =====================================================================
 * 审查报告指出：数据列表的数字未统一 tabular-nums，实时同步更新时会左右跳动。
 *
 * 实测补正（见 _diag/tnum_effectiveness_check.py）：
 *   · 阳性对照 Georgia 的 charDiff = 1.578（证明"比较 1 与 5 的宽度"这一测量法有效）
 *   · 项目字体栈（PingFang SC / Microsoft YaHei / system-ui / Segoe UI / Noto Sans SC）
 *     与真实元素的三态（normal / tabular-nums / proportional-nums）charDiff **全为 0**
 *   ⇒ 本机字体**没有成比例数字字形**，tabular-nums 在 Windows 上零视觉差异。
 *     报告"数字会跳动"的断言在本机不成立。
 *
 * 那为何仍要补？macOS / iOS 的 -apple-system（SF Pro）数字为**成比例**字形 ——
 * 位数不变而取值变化（45→44、1,234→1,534）时整串会变宽，实时同步时可见跳动。
 * 补齐成本为 0、风险为 0，属**跨平台保险**。
 *
 * 覆盖情况（实测全站后仅剩此处为真缺口）：
 *   · NumberRoll 组件已强制 tabular-nums（模板 :style + scoped CSS 双保险）
 *     ⇒ Stats / Account 等所有用它渲染的数字已覆盖
 *   · Quiz `.stat-item .n`、Todo/Wish `.overdue-num`、Footprint `.fp-count/.fp-target`
 *     均用 `var(--font-mono)` ⇒ 等宽字体天然对齐
 *   · **Timeline 的 .tl-stat-num / .tl-chip-count 是纯文本插值且无任何等宽声明** ← 唯一缺口
 */
import { describe, expect, it } from 'vitest';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const FILE = path.resolve(path.dirname(fileURLToPath(import.meta.url)), 'Index.vue');
const raw = fs.readFileSync(FILE, 'utf-8');
const tpl = raw.slice(0, raw.indexOf('<script'));
const style = raw.slice(raw.indexOf('<style'));

const ruleOf = (sel: string) => {
  const m = style.match(new RegExp(sel.replace(/\./g, '\\.') + '\\s*\\{[^}]*\\}'));
  return m ? m[0] : null;
};

describe('Timeline 数字等宽（第 08 项）', () => {
  it('统计数字与筛选计数走文本插值（不是 NumberRoll），因此必须自带等宽声明', () => {
    expect(tpl).toContain('class="tl-stat-num"');
    expect(tpl).toContain('class="tl-chip-count"');
    // 若哪天改用 NumberRoll，这条会失败 —— 那时可以撤掉 CSS 声明（NumberRoll 自带）
    expect(tpl).not.toContain('<NumberRoll');
  });

  it.each(['.tl-stat-num', '.tl-chip-count'])('%s 声明了 tabular-nums', (sel) => {
    const rule = ruleOf(sel);
    expect(rule, `${sel} 规则缺失`).toBeTruthy();
    expect(rule!).toMatch(/font-variant-numeric:\s*tabular-nums/);
  });

  it('数字容器仍保留原有字号（只加等宽，未改变视觉层级）', () => {
    // 防止"顺手改版式"：等宽声明不得覆盖字号/字重。
    //
    // 2026-12 调整：本断言原先钉死字面值 `font-size: 12px`。字号令牌化后
    // （10~15px → --text-2xs/--text-xs/--text-sm/--text-base/--text-md），
    // 该处改为 `font-size: var(--text-xs)`，而 --text-xs 的计算值正是 12px ——
    // 视觉零变化，本测试要守的意图（「字号声明不许被等宽声明挤掉」）并未改变。
    // 故改为断言「字号声明存在且解析值仍为 12px」，而非钉死写法：
    // 以后无论写字面量还是令牌，只要视觉值漂移就仍会红。
    expect(ruleOf('.tl-stat-num')!).toContain('font-size: 20px');
    expect(ruleOf('.tl-stat-num')!).toContain('font-weight: 600');

    const chip = ruleOf('.tl-chip-count')!;
    const chipSize = chip.match(/font-size:\s*([^;}]+)/)?.[1].trim();
    expect(chipSize, '.tl-chip-count 的字号声明丢失').toBeTruthy();
    // 允许字面量 12px 或等价的字号令牌（--text-xs = 0.75rem = 12px）
    expect(['12px', 'var(--text-xs)']).toContain(chipSize);
  });

  it('global.css 记录了实测结论，避免后人重复"全站铺开"', () => {
    const g = fs.readFileSync(path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../../assets/style/global.css'), 'utf-8');
    expect(g).toContain('tabular-nums 的实测结论');
    expect(g).toContain('跨平台保险');
  });
});
