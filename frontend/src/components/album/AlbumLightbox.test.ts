/**
 * AlbumLightbox 无障碍 · 防回归（路线图第 08 项）
 * =====================================================================
 * 审查报告的第 10 项列了两条，实测后**一条被证伪、一条被换成更有价值的缺口**：
 *
 * ① 「AlbumLightbox 是全站唯一有 animation 却无 reduce-motion 兜底的组件」
 *    → **证伪**。global.css 已有**通配式**收敛规则（不是逐个组件补）：
 *      html.reduce-motion *, ::before, ::after { animation-duration: .001ms !important;
 *                                                animation-iteration-count: 1 !important; }
 *      以及镜像系统偏好的 @media (prefers-reduced-motion: reduce) 同名规则。
 *      `!important` 在层叠中优先于任何非 important 声明，scoped 规则的特异性
 *      不构成抵抗 ⇒ .ring 的 `lb-spin 0.8s linear infinite` 必然被压成瞬时单次。
 *      实测旁证：任意元素在 reduce-motion 态下 animation-duration 读出 1e-06s。
 *      （残余体验：旋转停止后静止半环形似"卡死"—— 但静止半环本身是无障碍通用的
 *        加载符号，属可改进而非缺陷。）
 *
 * ② 真正值得补的是：spinner 对**读屏用户完全不可见** —— 它是个纯装饰 <div>，
 *    没有 role / aria-label。用户点击照片后若加载较慢，读屏只会停在"什么都没有"。
 *    → 补 role="status" + aria-live="polite" + aria-label。
 */
import { describe, expect, it } from 'vitest';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../../..');
const FILE = path.resolve(path.dirname(fileURLToPath(import.meta.url)), 'AlbumLightbox.vue');
const raw = fs.readFileSync(FILE, 'utf-8');
const tpl = raw.slice(0, raw.indexOf('<script'));
const style = raw.slice(raw.indexOf('<style'));

describe('AlbumLightbox 无障碍（第 08 项）', () => {
  it('加载指示对读屏可见（role=status + aria-live + 文案）', () => {
    const spinner = tpl.match(/<div[\s\S]{0,400}?class="lb-spinner"[\s\S]{0,200}?>/);
    expect(spinner, '未找到 .lb-spinner 标签').toBeTruthy();
    const tag = spinner![0];
    expect(tag).toContain('role="status"');
    expect(tag).toContain('aria-live="polite"');
    expect(tag).toMatch(/aria-label="[^"]+"/);
  });

  it('旋转动画本身仍在（不因无障碍改动而削弱加载反馈）', () => {
    expect(style).toMatch(/animation:\s*lb-spin\s+0\.8s\s+linear\s+infinite/);
    expect(style).toContain('@keyframes lb-spin');
  });

  it('减动效由全局通配规则收敛，组件无需自带兜底（防误加冗余声明）', () => {
    const globalCss = fs.readFileSync(path.join(ROOT, 'src/assets/style/global.css'), 'utf-8');
    // 全局两条（应用内开关 + 系统偏好镜像）
    expect(globalCss).toMatch(/\.reduce-motion \*[\s\S]{0,200}?animation-duration:\s*0\.001ms\s*!important/);
    expect(globalCss).toMatch(/prefers-reduced-motion:\s*reduce/);
    expect(globalCss).toMatch(/animation-iteration-count:\s*1\s*!important/);
    // 组件自身不该再写一遍局部兜底（重复即冗余，且会掩盖全局规则失效）
    expect(style).not.toContain('prefers-reduced-motion');
    expect(style).not.toMatch(/\.reduce-motion\s+\.ring/);
  });
});
