/**
 * 内容列宽令牌化 · 防回归（路线图第 08 项）
 * =====================================================================
 * 审查报告指出：每个页面用各自内联的 max-width 约束内容列，四档并存
 * （720 / 880 / 960 / 1100）。桌面端切页时正文列宽度会跳变 ——
 * 视觉上「同一个 App 的不同页面像不同 App」。
 *
 * 实测补正：报告漏列了 Todo 与 Wish —— 它们同样是 960px，
 * 所以 960 档实为 4 个页面（Album / Conflict / Todo / Wish），
 * 而 Todo/Wish 与 880 档的 Diary/Footprint 是**同类列表页**，
 * 这才是真正的不一致来源。
 *
 * 归并原则：按**内容类型**而非页面名分派到三档语义令牌 ——
 *   narrow(720)  表单 / 数据密集：Setting, Stats
 *   read(880)    阅读 / 列表（主力档）：其余 12 个
 *   wide(1100)   工作区 / 视觉网格：Timeline, Album
 * 其中 Album 960→1100 是净收益（网格 auto-fill minmax(160px) 由 5 列升到 6 列）；
 * Todo/Wish/Conflict 960→880 时网格列数不变（minmax(260px) 在两档下都是 3 列），
 * 只是卡片略窄 —— 变化最小的一档。
 *
 * 令牌用 Tailwind v4 的 `--container-*` 命名空间（max-width 的官方约定）。
 */
import { describe, expect, it } from 'vitest';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const SRC = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../..');
const GLOBAL_CSS = fs.readFileSync(path.join(SRC, 'assets/style/global.css'), 'utf-8');

/** 视图 → [容器选择器, 期望令牌档] */
const ROSTER: Array<[string, string, string]> = [
  // narrow —— 表单 / 数据密集
  ['views/Setting/Index.vue', '.set-page', 'narrow'],
  ['views/Stats/Index.vue', '.stats', 'narrow'],
  // read —— 阅读 / 列表（主力档）
  ['views/Account/Index.vue', '.account', 'read'],
  ['views/Anniversary/Index.vue', '.anniv-page', 'read'],
  ['views/Board/Index.vue', '.board-page', 'read'],
  ['views/Conflict/Index.vue', '.conflict-page', 'read'],
  ['views/DatePlan/Index.vue', '.dateplan', 'read'],
  ['views/Diary/Index.vue', '.diary-page', 'read'],
  ['views/Footprint/Index.vue', '.footprint-page', 'read'],
  ['views/Home/Index.vue', '.home', 'read'],
  ['views/Message/Index.vue', '.msg-page', 'read'],
  ['views/Quiz/Index.vue', '.quiz-page', 'read'],
  ['views/Todo/Index.vue', '.todo-page', 'read'],
  ['views/Wish/Index.vue', '.wish-page', 'read'],
  // wide —— 工作区 / 视觉网格
  ['views/Album/Index.vue', '.album-page', 'wide'],
  ['views/Timeline/Index.vue', '.tl-root', 'wide'],
  // 第 17 处（审查报告漏列）：路由级骨架屏。原写死 720px，
  // 与真实内容列不一致 ⇒ 加载瞬间骨架 720 铺开、内容 880 落位会横向跳一下。
  ['AppRoot.vue', '.route-skeleton', 'read'],
];

const legible = (rel: string) => fs.readFileSync(path.join(SRC, rel), 'utf-8');

describe('内容列宽令牌（第 08 项）', () => {
  it('三档令牌在 @theme 中定义，且语义分组清晰', () => {
    expect(GLOBAL_CSS).toContain('--container-narrow: 720px;');
    expect(GLOBAL_CSS).toContain('--container-read: 880px;');
    expect(GLOBAL_CSS).toContain('--container-wide: 1100px;');
  });

  it.each(ROSTER)('%s 的 %s 走 --container-%s 而非魔法数字', (rel, sel, token) => {
    const css = legible(rel);
    const rule = css.match(new RegExp(sel.replace(/\./g, '\\.') + '\\s*\\{[^}]*\\}'));
    expect(rule, `${rel} 中找不到 ${sel} 规则`).toBeTruthy();
    expect(rule![0]).toContain(`max-width: var(--container-${token})`);
    // 规则内不得再出现裸 px 内容宽
    expect(rule![0]).not.toMatch(/max-width:\s*(720|880|960|1100)px/);
  });

  it('全站视图不再出现裸内容宽（960 档应彻底消失）', () => {
    const offenders: string[] = [];
    for (const [rel] of ROSTER) {
      const css = legible(rel);
      // 只挑内容列语境的四个历史取值；弹窗宽度（420/440/460/580）与
      // 媒体查询断点（767/520）不在此列，不会误伤
      for (const m of css.matchAll(/max-width:\s*(720|880|960|1100)px/g)) {
        offenders.push(`${rel}: ${m[0]}`);
      }
    }
    expect(offenders, `仍有裸内容宽：\n${offenders.join('\n')}`).toEqual([]);
  });

  it('档位收敛到 3 档（不再有四档并存）', () => {
    const used = new Set(ROSTER.map(([, , t]) => t));
    expect([...used].sort()).toEqual(['narrow', 'read', 'wide']);
    // read 是主力档：绝大多数页面
    expect(ROSTER.filter(([, , t]) => t === 'read').length).toBeGreaterThanOrEqual(12);
  });

  it('960 档归并方向有据：Todo/Wish/Conflict 是同列数的列表页，Album 是网格页', () => {
    // 这四个页面原本都是 960 —— 前三个归 read（列数不变），Album 归 wide（多一列）
    const todo = legible('views/Todo/Index.vue');
    const wish = legible('views/Wish/Index.vue');
    const conflict = legible('views/Conflict/Index.vue');
    const album = legible('views/Album/Index.vue');
    // 卡片网格 minmax(260px) —— 880 与 960 下均为 3 列
    expect(todo).toMatch(/grid-template-columns: repeat\(auto-fill, minmax\(260px, 1fr\)\)/);
    expect(wish).toMatch(/grid-template-columns: repeat\(auto-fill, minmax\(260px, 1fr\)\)/);
    expect(conflict).toMatch(/grid-template-columns: repeat\(auto-fill, minmax\(260px, 1fr\)\)/);
    // 相册是更细的网格（160px）—— 变宽能多排一列
    expect(album).toMatch(/grid-template-columns: repeat\(auto-fill, minmax\(160px, 1fr\)\)/);
  });
});
