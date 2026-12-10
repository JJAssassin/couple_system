// @vitest-environment jsdom
/**
 * Sidebar 浮动面板接线测试。
 * 契约：collapsed=true → 收起 72px 图标栏，悬停/键盘聚焦时展开并显字，移出后收起；
 * collapsed=false → 常驻展开（移动端抽屉）；消息面板打开期间不收起（否则面板被挤出窄条）。
 *
 * 结构契约（2026-09-18 重构）：侧栏是「两层」结构——
 *   .side-bg    外观层（圆角/边框/阴影，宽度真实变化 72⇄240，不被裁切）
 *   .side-panel 内容层（恒定 240px，只做 clip-path 裁切；悬停/焦点监听挂在这一层，
 *              因为外层盒子 pointer-events:none、且 clip-path 会限定命中测试范围）
 * 外观层必须是内容层的「兄弟」而非后代，否则会被内容层的 clip-path 一起裁掉。
 */
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { nextTick } from 'vue';
import { mount, flushPromises } from '@vue/test-utils';
import Sidebar from './Sidebar.vue';

const hoisted = vi.hoisted(() => ({
  get: vi.fn(),
  partner: { status: { isBound: true, partner: { nickName: '小美' } }, load: vi.fn() },
  notify: { success: vi.fn(), requestError: vi.fn() },
  readAll: vi.fn(),
  readMessage: vi.fn(),
}));

vi.mock('@/utils/request', () => ({ default: { get: hoisted.get } }));
vi.mock('@/api/message', () => ({ readAll: hoisted.readAll, readMessage: hoisted.readMessage }));
vi.mock('@/store/partnerStore', () => ({ usePartnerStore: () => hoisted.partner }));
vi.mock('@/store/notifyStore', () => ({ useNotifyStore: () => hoisted.notify }));
vi.mock('@/store/settingStore', () => ({ useSettingStore: () => ({ reduceMotion: false }) }));
vi.mock('@/composables/useRealtime', () => ({
  useRealtime: () => ({
    partnerOnline: { value: false },
    partnerState: { value: 'offline' },
    partnerTypingIn: { value: null },
    onSync: vi.fn(),
  }),
}));
vi.mock('@/composables/useHaptic', () => ({ hapticForAction: vi.fn() }));
vi.mock('vue-router', () => ({ useRouter: () => ({ push: vi.fn() }) }));
vi.mock('gsap', () => ({ gsap: { fromTo: vi.fn() } }));

const NAV_COUNT = 16; // 导航项数量（不含底部「设置」之外的隐藏项）

function mountSidebar(collapsed: boolean) {
  return mount(Sidebar, {
    props: { collapsed },
    global: { stubs: { RouterLink: { template: '<a><slot /></a>' } } },
  });
}

describe('Sidebar 浮动面板 / 悬停展开', () => {
  let w: ReturnType<typeof mount>;

  beforeEach(() => {
    hoisted.get.mockReset();
    hoisted.get.mockImplementation(async (url: string) => {
      if (url === '/message/unread/count') return { data: { data: 2 } };
      if (url === '/home/nearestanniversary') return { data: { data: [{ daysLeft: 5 }] } };
      if (url === '/message/list') return { data: { data: { items: [] } } };
      return { data: { data: null } };
    });
  });
  afterEach(() => {
    w?.unmount();
    document.body.innerHTML = '';
  });

  it('收起态为图标栏（无文字），悬停展开显字，移出后重新收起', async () => {
    w = mountSidebar(true);
    await flushPromises();

    expect(w.find('.sidebar').classes()).toContain('collapsed');
    expect(w.findAll('.lbl')).toHaveLength(0);
    expect(w.find('.brand-name').exists()).toBe(false);

    await w.find('.side-panel').trigger('mouseenter');
    expect(w.find('.sidebar').classes()).not.toContain('collapsed');
    expect(w.findAll('.lbl')).toHaveLength(NAV_COUNT);
    expect(w.find('.brand-name').exists()).toBe(true);

    await w.find('.side-panel').trigger('mouseleave');
    expect(w.find('.sidebar').classes()).toContain('collapsed');
    expect(w.findAll('.lbl')).toHaveLength(0);
  });

  it('collapsed=false（移动端抽屉）常驻展开，鼠标移出也不收起', async () => {
    w = mountSidebar(false);
    await flushPromises();

    expect(w.find('.sidebar').classes()).not.toContain('collapsed');
    expect(w.findAll('.lbl')).toHaveLength(NAV_COUNT);

    await w.find('.side-panel').trigger('mouseenter');
    await w.find('.side-panel').trigger('mouseleave');
    expect(w.find('.sidebar').classes()).not.toContain('collapsed');
    expect(w.findAll('.lbl')).toHaveLength(NAV_COUNT);
  });

  it('键盘焦点进入即展开；焦点移出侧栏后才收起（栏内移动保持展开）', async () => {
    w = mountSidebar(true);
    await flushPromises();

    await w.find('.side-panel').trigger('focusin');
    expect(w.find('.sidebar').classes()).not.toContain('collapsed');

    const root = w.find('.side-panel').element as HTMLElement;
    const inner = w.find('.nav-item').element;
    // 焦点仅在侧栏内部移动 → 保持展开
    (w.vm as any).onFocusOut({ currentTarget: root, relatedTarget: inner });
    await nextTick();
    expect(w.find('.sidebar').classes()).not.toContain('collapsed');

    // 焦点移出侧栏（Tab 到内容区）→ 收起
    (w.vm as any).onFocusOut({ currentTarget: root, relatedTarget: document.body });
    await nextTick();
    expect(w.find('.sidebar').classes()).toContain('collapsed');
  });

  it('消息面板打开期间保持展开，避免面板被挤进 72px 窄条', async () => {
    w = mountSidebar(true);
    await flushPromises();

    await w.find('.side-panel').trigger('mouseenter');
    await w.find('.side-panel').trigger('mouseleave'); // 打开面板前先移出鼠标
    expect(w.find('.sidebar').classes()).toContain('collapsed');

    await (w.vm as any).togglePanel();
    await flushPromises();
    expect((w.vm as any).panelOpen).toBe(true);
    expect(w.find('.sidebar').classes()).not.toContain('collapsed');

    (w.vm as any).panelOpen = false;
    await flushPromises();
    expect(w.find('.sidebar').classes()).toContain('collapsed');
  });

  it('收起态下伴侣胶囊只留图标（高度稳定，导航不上下跳动）', async () => {
    w = mountSidebar(true);
    await flushPromises();

    const chip = w.find('.partner-chip');
    expect(chip.exists()).toBe(true); // 收起时仍渲染，只是文字淡出
    expect(chip.find('span').exists()).toBe(false);

    await w.find('.side-panel').trigger('mouseenter');
    expect(w.find('.partner-chip span').exists()).toBe(true);
  });

  it('两层结构：外观层 .side-bg 是内容层 .side-panel 的兄弟（不被其 clip-path 裁掉）', async () => {
    w = mountSidebar(true);
    await flushPromises();

    const bg = w.find('.side-bg');
    expect(bg.exists()).toBe(true);
    // 关键：背景层不能是内容层的后代，否则圆角 / 边框 / 阴影会随 clip-path 一起被裁，
    // 收起态就会退化成「右缘被切断的半截面板」
    expect(w.find('.side-panel .side-bg').exists()).toBe(false);
    expect((bg.element.parentElement as HTMLElement).classList.contains('sidebar')).toBe(true);

    // 内容层承载全部交互（悬停源在受 clip-path 约束的层上，收起态不会误触右侧内容区）
    expect(w.find('.side-panel nav .nav-item').exists()).toBe(true);
  });
});

/**
 * 路线图第 08 项 · 无障碍：消息项键盘可达。
 *
 * 审查报告指出：`.msg-list li` 绑了 @click 标记已读，但无 role / tabindex /
 * 键盘处理 ⇒ 键盘用户无法标记已读（指针用户专属功能）。
 *
 * 修法：li 补 role="button" + tabindex="0" + @keydown.enter / @keydown.space
 * （并给 <ul> 显式 role="list"，避免子元素非 listitem 时列表语义丢失）。
 * 另有一处配套：.panel 是 overflow:auto —— 全局 :focus-visible 的 2px **外**
 * 描边会被滚动容器裁掉，故消息项焦点环必须改内缩（outline-offset:-2px）。
 */
describe('Sidebar 消息面板 · 键盘可达（第 08 项）', () => {
  let w: ReturnType<typeof mount>;

  beforeEach(() => {
    hoisted.readMessage.mockReset();
    hoisted.get.mockReset();
    hoisted.get.mockImplementation(async (url: string) => {
      if (url === '/message/unread/count') return { data: { data: 1 } };
      if (url === '/message/list') {
        return {
          data: {
            data: {
              items: [
                { id: 7, title: '纪念日提醒', content: '还有 5 天', isRead: false, createTime: '2026-09-21T10:00:00' },
              ],
            },
          },
        };
      }
      return { data: { data: null } };
    });
  });
  afterEach(() => {
    w?.unmount();
    document.body.innerHTML = '';
  });

  it('消息项带按钮语义且可聚焦（键盘用户能 Tab 到它）', async () => {
    w = mountSidebar(true);
    await flushPromises();
    await (w.vm as any).togglePanel();
    await flushPromises();

    const li = w.find('.msg-list li');
    expect(li.exists()).toBe(true);
    expect(li.attributes('role')).toBe('button');
    expect(li.attributes('tabindex')).toBe('0');
    // 未读状态要让读屏知道（视觉上是玫瑰底色，读屏读不到颜色）
    expect(li.attributes('aria-label')).toContain('未读');
    // ul 显式声明列表语义，补偿 li 被改成 button 角色后的丢失
    expect(w.find('.msg-list').attributes('role')).toBe('list');
  });

  it('Enter 与 Space 都能标记已读；已读后再按不重复请求', async () => {
    w = mountSidebar(true);
    await flushPromises();
    await (w.vm as any).togglePanel();
    await flushPromises();

    const li = w.find('.msg-list li');
    await li.trigger('keydown.enter');
    await flushPromises();
    expect(hoisted.readMessage).toHaveBeenCalledWith(7);

    // markRead 内部有 `if (m.isRead) return` 幂等保护 —— 已读后再按 Space 不应再发请求
    hoisted.readMessage.mockClear();
    await li.trigger('keydown.space');
    await flushPromises();
    expect(hoisted.readMessage).not.toHaveBeenCalled();
  });

  it('焦点环内缩：.panel overflow:auto 会裁掉全局 2px 外描边', () => {
    const raw = fs.readFileSync(
      path.resolve(path.dirname(fileURLToPath(import.meta.url)), 'Sidebar.vue'),
      'utf-8',
    );
    const style = raw.slice(raw.indexOf('<style'));
    // 面板是滚动容器（焦点环外扩会被裁）
    const panel = style.match(/\.panel\s*\{[^}]*\}/);
    expect(panel, '.panel 规则缺失').toBeTruthy();
    expect(panel![0]).toMatch(/overflow:\s*auto/);
    // 因此消息项必须有内缩焦点环
    const ring = style.match(/\.msg-list li:focus-visible\s*\{[^}]*\}/);
    expect(ring, '消息项 focus-visible 规则缺失（焦点环会被 .panel 裁掉）').toBeTruthy();
    expect(ring![0]).toMatch(/outline-offset:\s*-2px/);
  });
});
