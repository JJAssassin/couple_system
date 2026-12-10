<template>
  <div class="shell" :data-module="route.name ? String(route.name).toLowerCase() : undefined">
    <!-- 全局极淡柔光背景：固定定位，置于所有内容之下、画布之上，贯穿全站 -->
    <teleport to="body">
      <AuroraBackdrop global />
      <RouteProgress />
    </teleport>

    <!-- 桌面 / 平板：常驻浮动侧栏。占位槽固定为「收起宽度」，侧栏本体的展开浮层不占位，
         因此悬停展开时内容区不会回流。无悬停能力的设备（触摸平板）常驻展开，占位槽同步加宽。 -->
    <div v-if="!isMobile()" class="side-slot" :class="{ 'side-slot-open': !canHover }">
      <Sidebar class="shell-side" :collapsed="canHover" />
    </div>

    <!-- 移动端：汉堡抽屉 -->
    <teleport to="body">
      <transition name="drawer-fade">
        <div v-if="isMobile() && drawerOpen" class="drawer-mask" role="button" tabindex="0" aria-label="关闭菜单" @click="drawerOpen = false" @keydown.enter.prevent="drawerOpen = false" @keydown.space.prevent="drawerOpen = false" />
      </transition>
      <transition name="drawer-slide">
        <aside v-if="isMobile() && drawerOpen" class="drawer">
          <Sidebar :collapsed="false" @navigated="drawerOpen = false" />
        </aside>
      </transition>
    </teleport>

    <div class="shell-main">
      <!-- 顶部磨砂导航条：面包屑 + 双人头像 + 主题切换 + 退出 -->
      <header class="topbar">
        <button v-if="isMobile()" class="tb-icon" aria-label="菜单" @click="drawerOpen = true">
          <HamburgerIcon :model-value="drawerOpen" />
        </button>
        <nav class="crumb">
          <span class="crumb-root">我们的小世界</span>
          <ChevronRight v-if="currentTitle" class="crumb-sep" :size="15" />
          <span v-if="currentTitle" class="crumb-cur">{{ currentTitle }}</span>
        </nav>

        <div class="tb-right">
          <button class="tb-icon" :aria-label="setting.dark ? '切换浅色' : '切换深色'" @click="setting.toggleDark()">
            <component :is="setting.dark ? Sun : Moon" :size="18" :stroke-width="1.8" />
          </button>

          <div class="avatars" :title="partnerName ? `你 & ${partnerName}` : '你'" role="button" tabindex="0" aria-label="进入设置" @click="goSetting" @keydown.enter.prevent="goSetting" @keydown.space.prevent="goSetting">
            <span class="avatar" :class="{ 'has-img': !!meAvatar }">
              <img v-if="meAvatar" :src="assetUrl(meAvatar)" alt="" />
              <template v-else>{{ meInitial }}</template>
            </span>
            <span class="avatar avatar-mate" :class="{ 'has-img': !!mateAvatar, online: partnerOnline }">
              <img v-if="mateAvatar" :src="assetUrl(mateAvatar)" alt="" />
              <template v-else>{{ mateInitial }}</template>
            </span>
          </div>

          <button class="tb-icon tb-logout" aria-label="退出登录" @click="logout">
            <LogOut :size="18" :stroke-width="1.8" />
          </button>
        </div>
      </header>

      <!-- 内容区（URL 驱动，淡入淡出转场）：<main> 地标，路由切换后接收焦点 -->
      <main id="main" ref="contentRef" class="content" tabindex="-1" @scroll="onContentScroll">
        <router-view v-slot="{ Component }">
          <PageTransition>
            <component :is="Component" />
          </PageTransition>
        </router-view>
      </main>
    </div>

    <!-- 移动端底部 TabBar -->
    <nav class="tabbar" v-if="isMobile()">
      <router-link
        v-for="t in tabItems"
        :key="t.to"
        :to="t.to"
        class="tab"
        @click="hapticForAction('tap'); drawerOpen = false"
      >
        <component :is="t.icon" :size="22" :stroke-width="1.8" class="tab-ico" />
        <span class="tab-lbl">{{ t.label }}</span>
      </router-link>
      <button class="tab" aria-label="更多" @click="hapticForAction('tap'); drawerOpen = true">
        <Menu :size="22" :stroke-width="1.8" />
        <span class="tab-lbl">更多</span>
      </button>
    </nav>
  </div>
</template>

<script setup lang="ts">
import { ref, computed, onMounted, onUnmounted } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import {
  Menu, Moon, Sun, LogOut, ChevronRight, Home, Wallet, MessageCircle, Sparkles,
} from 'lucide-vue-next';
import Sidebar from './Sidebar.vue';
import PageTransition from '@/components/Common/PageTransition.vue';
import AuroraBackdrop from '@/components/Common/AuroraBackdrop.vue';
import RouteProgress from '@/components/Common/RouteProgress.vue';
import { prefetchRoutes } from '@/router';
import { titleForPath } from '@/config/nav';
import { HamburgerIcon } from '@/interactions';
import { isMobile, useDevice } from '@/composables/useDevice';
import { useAuthStore } from '@/store/authStore';
import { assetUrl } from '@/config/server';
import { usePartnerStore } from '@/store/partnerStore';
import { useSettingStore } from '@/store/settingStore';
import { useRealtime } from '@/composables/useRealtime';
import { hapticForAction } from '@/composables/useHaptic';

useDevice();
const route = useRoute();
const router = useRouter();
const auth = useAuthStore();
const partner = usePartnerStore();
const setting = useSettingStore();
const { partnerOnline } = useRealtime();

/* 路由切换后将焦点移到主内容区（WCAG 2.4.3 焦点顺序 / 可预测导航） */
const removeRouteFocus = router.afterEach(() => {
  requestAnimationFrame(() => {
    document.getElementById('main')?.focus();
  });
});

const drawerOpen = ref(false);

/* 自动隐藏滚动条：滚动时显示、空闲后淡出（桌面端常驻滚动条体验优化；
   iOS 本就是 overlay 行为无需处理）。用 is-scrolling 类切换，避免布局抖动。 */
const contentRef = ref<HTMLElement | null>(null);
let scrollHideTimer: number | undefined;
function onContentScroll() {
  const el = contentRef.value;
  if (!el) return;
  el.classList.add('is-scrolling');
  if (scrollHideTimer) window.clearTimeout(scrollHideTimer);
  scrollHideTimer = window.setTimeout(() => {
    el.classList.remove('is-scrolling');
  }, 900);
}

// 移动端底部 TabBar：4 个主入口 + 「更多」打开抽屉（完整导航）
const tabItems = [
  { to: '/home', label: '首页', icon: Home },
  { to: '/account', label: '记账', icon: Wallet },
  { to: '/board', label: '留言板', icon: MessageCircle },
  { to: '/quiz', label: '默契', icon: Sparkles },
];

/* 浮动侧栏：有悬停能力（鼠标 / 触控板）→ 默认收起 72px、悬停展开 240px；
   无悬停能力（触摸平板）→ 无法悬停，常驻展开，占位槽同步加宽。 */
const canHover = ref(
  typeof window !== 'undefined' && typeof window.matchMedia === 'function'
    ? window.matchMedia('(hover: hover)').matches
    : true,
);
onMounted(() => {
  if (!partner.status) partner.load();
  // 首屏后空闲预取所有页面 chunk，消除点击导航的等待感
  prefetchRoutes();
  // 离线数据预取（方向④）：空闲静默拉取核心模块读接口，SW 会写入 pw-api-v1 缓存，
  // 弱网/离线时前端自动读缓存降级（见 request.ts readApiCache）
  prefetchData();
});
onUnmounted(() => {
  if (scrollHideTimer) window.clearTimeout(scrollHideTimer);
  removeRouteFocus();
});

/* 离线数据预取：核心模块读接口（GET），供 SW 缓存；失败静默忽略 */
function prefetchData() {
  if (!('caches' in window) || !auth.accessToken) return;
  const now = new Date();
  const year = now.getFullYear();
  // 2026-12 修正：原先写死 `month=8`（魔法数字），永远预取 8 月的账目 ——
  // 非 8 月时这是一次注定拿不到数据的无效请求，还污染 SW 缓存。改为当前年月。
  const month = now.getMonth() + 1;
  const urls = [
    '/api/home/dashboard',
    '/api/home/loveinfo',
    '/api/wish/list',
    '/api/album/list?page=1&pageSize=5',
    '/api/anniversary/list?page=1&pageSize=50',
    '/api/timeline/list',
    `/api/account/list?year=${year}&month=${month}`,
  ];
  const h = { Authorization: `Bearer ${auth.accessToken}` };
  const run = () => urls.forEach((u) => fetch(u, { headers: h }).catch(() => {}));
  if ('requestIdleCallback' in window) {
    (window as unknown as { requestIdleCallback: (cb: () => void) => void }).requestIdleCallback(run);
  } else {
    setTimeout(run, 2500);
  }
}

/* 面包屑当前页标题：与侧栏共用 config/nav.ts 的单一映射（2026-12 收敛）。
   此前这里另有一份 TITLE_MAP，键是小写 route.name（home / dateplan…），
   而 route.name 实际是 PascalCase（Home / DatePlan）—— 键永远对不上，
   currentTitle 恒为 ''，面包屑里的「当前页」从未渲染过（移动端 CSS 早已把它
   display:none，所以长期没人发现）。现在直接按 route.path 查表，无大小写陷阱。 */
const currentTitle = computed(() => titleForPath(route.path));

/* 双人头像 */
const meAvatar = computed(() => auth.profile?.avatar || '');
const mateAvatar = computed(() => partner.status?.partner?.avatar || '');
const meInitial = computed(() => (auth.profile?.nickName || '我').slice(0, 1).toUpperCase());
const mateInitial = computed(() => (partner.status?.partner?.nickName || 'TA').slice(0, 1).toUpperCase());
const partnerName = computed(() => partner.status?.partner?.nickName || '');

function logout() {
  auth.logout();
  router.push('/login');
}
// 顶栏双人头像点击 → 进入设置（移动端侧栏底部「设置」在矮屏易被 Home Indicator 遮挡时的快捷入口）
function goSetting() {
  if (route.path !== '/setting') router.push('/setting');
}
</script>

<style scoped>
/* 固定为视口高度，内容区在内部滚动（iOS 独立模式 body 滚动不可靠，
   必须内部滚动容器，否则超出视口的内容不可达 / 被 Home Indicator 遮挡） */
.shell { display: flex; height: 100dvh; background: transparent; }
/* 浮动侧栏占位槽：固定为「16 边距 + 72 收起宽 + 16 间距」= 104px。
   侧栏本体是 fixed 浮层、不参与布局，所以悬停展开时内容区不回流。 */
.side-slot { flex: 0 0 104px; }
/* 触摸设备无法悬停 → 侧栏常驻展开，占位槽同步为「16 + 240 + 16」= 272px */
.side-slot-open { flex: 0 0 272px; }
.shell-main { flex: 1; min-width: 0; display: flex; flex-direction: column; min-height: 0; }

/* 顶部磨砂条 */
.topbar {
  position: sticky; top: 0; z-index: 40;
  display: flex; align-items: center; gap: 16px;
  box-sizing: border-box;
  /* 灵动岛/状态栏安全区：导航条整体下沉，内容落在可见区，不再被遮挡 */
  height: calc(60px + env(safe-area-inset-top));
  padding: 0 24px;
  padding-top: calc(0px + env(safe-area-inset-top));
  background: color-mix(in srgb, var(--color-surface) 78%, transparent);
  -webkit-backdrop-filter: saturate(180%) blur(12px);
  backdrop-filter: saturate(180%) blur(12px);
  border-bottom: 1px solid var(--color-border);
}
/* 顶栏底缘的身份发丝线：翻页时这一条 1px 会换色 —— 全站最轻的「你到了哪一页」提示。
   压在 border-bottom 之上、只 30% 混合，任何模块色都不会显得抢眼。 */
.topbar::after {
  content: ''; position: absolute; left: 0; right: 0; bottom: -1px; height: 1px;
  background: color-mix(in srgb, var(--module-accent, var(--color-rose)) 30%, transparent);
  transition: background-color 260ms var(--ease-love);
  pointer-events: none;
}
.crumb { display: flex; align-items: center; gap: 8px; min-width: 0; }
.crumb-root { font-size: 13px; color: var(--color-ink-3); white-space: nowrap; }
.crumb-sep { color: var(--color-ink-3); flex: 0 0 auto; }
.crumb-cur { font-size: 15px; font-weight: 600; color: var(--color-ink); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
/* 当前页标题前的 7px 身份方点（沿用全站 .card-dot 的语汇与尺寸，圆角 2px 与方点一致） */
.crumb-cur::before {
  content: ''; display: inline-block; width: 7px; height: 7px; border-radius: 2px;
  background: var(--module-accent, var(--color-rose));
  margin-right: 8px; vertical-align: 1px; flex: 0 0 auto;
}

.tb-right { margin-left: auto; display: flex; align-items: center; gap: 10px; }
.tb-icon {
  position: relative;
  display: inline-flex; align-items: center; justify-content: center;
  width: 38px; height: 38px; border-radius: 10px; cursor: pointer;
  border: 1px solid transparent; background: transparent; color: var(--color-ink-2);
  transition: transform var(--dur-micro) var(--fx-ease-back, cubic-bezier(0.34, 1.56, 0.64, 1)),
    color var(--dur-micro) var(--ease-love), background var(--dur-micro) var(--ease-love);
}
.tb-icon:active { transform: scale(0.96); }
.tb-icon::before { content: ''; position: absolute; inset: -4px; border-radius: inherit; }
.tb-icon:hover { color: var(--color-rose-text); background: var(--color-rose-soft); }
.tb-logout:hover { color: var(--color-rose-text); }

.avatars { position: relative; display: flex; align-items: center; cursor: pointer; }
.avatars::before { content: ''; position: absolute; inset: -5px; border-radius: inherit; }
.avatar {
  width: 34px; height: 34px; border-radius: 50%; display: grid; place-items: center;
  font-size: 13px; font-weight: 600; color: var(--color-on-primary); overflow: hidden;
  background: linear-gradient(135deg, var(--color-rose) 0%, var(--color-rose-vivid) 100%);
  border: 2px solid var(--color-surface);
}
.avatar img { width: 100%; height: 100%; object-fit: cover; }
.avatar-mate { margin-left: -10px; background: linear-gradient(135deg, var(--color-cocoa), var(--color-ink-2)); }
.avatar-mate.online { box-shadow: 0 0 0 2px var(--color-surface), 0 0 0 4px var(--color-status-online); }

/* 内容区内部滚动：min-height:0 允许在 flex 列中收缩并出现滚动条；
   -webkit-overflow-scrolling 提供 iOS 惯性滚动；overscroll-behavior 防止滚动链抖动。
   满宽滚动（不居中），使滚动条贴视口右缘；视觉居中列由内层 .page-wrap 负责。 */
.content {
  flex: 1; width: 100%;
  /* 上内边距走令牌：页内吸顶元素要用 top: calc(-1 * var(--content-pad-top)) 抵消它，
     才能贴到顶栏下沿（Chrome 的 sticky 约束基准是内容盒，见 global.css 该令牌注释） */
  padding: var(--content-pad-top) 24px 48px;
  min-height: 0; overflow-y: auto; -webkit-overflow-scrolling: touch; overscroll-behavior: contain;
}
@media (max-width: 767px) {
  .topbar { padding: calc(0px + env(safe-area-inset-top)) 14px 0; gap: 10px; }
  /* 移动端：底部预留 TabBar(58px) + iOS 底部安全区，确保最后一块内容可滚到、不被遮挡 */
  .content { padding: var(--content-pad-top) 16px; padding-bottom: calc(80px + env(safe-area-inset-bottom)); }
  .crumb-root { display: none; }
  .crumb-cur { display: none; }
  .tb-right { gap: 6px; }
  .avatar { width: 30px; height: 30px; font-size: 12px; }
  .avatar-mate { margin-left: -8px; }
  .avatar-mate.online { box-shadow: 0 0 0 2px var(--color-surface), 0 0 0 3.5px var(--color-status-online); }
}

/* 移动端抽屉 */
.drawer-mask { position: fixed; inset: 0; z-index: 70; background: rgba(31, 41, 55, 0.4); }
/* 抽屉同为浮动面板形态：外层让出 16px 边距（16 + 240 + 16 = 272），
   投影由 Sidebar 自身的浮动阴影承担，故此处不再叠加 */
.drawer {
  position: fixed; top: 0; left: 0; bottom: 0; z-index: 71;
  width: 272px; padding: 16px; box-sizing: border-box;
}

/* 移动端底部 TabBar */
.tabbar {
  position: fixed; left: 0; right: 0; bottom: 0; z-index: 50;
  display: flex; align-items: stretch; justify-content: space-around;
  height: 58px; padding-bottom: calc(0px + env(safe-area-inset-bottom));
  background: color-mix(in srgb, var(--color-surface) 88%, transparent);
  -webkit-backdrop-filter: saturate(180%) blur(12px);
  backdrop-filter: saturate(180%) blur(12px);
  border-top: 1px solid var(--color-border);
}
.tab {
  flex: 1; display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 3px;
  color: var(--color-ink-3); text-decoration: none; cursor: pointer; background: none; border: none;
  font-size: 11px; padding: 4px 0; transition: color var(--dur-micro) var(--ease-love), transform var(--dur-micro) var(--fx-ease-back, cubic-bezier(0.34, 1.56, 0.64, 1));
}
.tab.router-link-active { color: var(--color-rose-text); }
/* 移动端激活 Tab 的顶部 2px 身份指示条（桌面的 3px 侧条在这里的等价物） */
.tab { position: relative; }
.tab.router-link-active::before {
  content: ''; position: absolute; top: 0; left: 50%; transform: translateX(-50%);
  width: 22px; height: 2px; border-radius: 0 0 2px 2px;
  background: var(--module-accent, var(--color-rose));
  transition: background-color 260ms var(--ease-love);
}
.tab:active { transform: scale(0.96); }
.tab-lbl { line-height: 1; }
.drawer-fade-enter-active, .drawer-fade-leave-active { transition: opacity var(--dur-pop) var(--ease-love); }
.drawer-fade-enter-from, .drawer-fade-leave-to { opacity: 0; }
.drawer-slide-enter-active, .drawer-slide-leave-active { transition: transform var(--dur-pop) var(--ease-love); }
.drawer-slide-enter-from, .drawer-slide-leave-to { transform: translateX(-100%); }
</style>

<!-- 自动隐藏滚动条（非 scoped：保证 ::-webkit-scrollbar 伪元素稳定生效）。
     默认透明（隐藏），滚动中(.is-scrolling)或悬停(.content:hover)时淡入显示；
     Firefox 用 scrollbar-*，WebKit 用 ::-webkit-scrollbar，均预留 9px 不引发布局抖动 -->
<style>
.content {
  scrollbar-width: thin;
  scrollbar-color: transparent transparent;
  transition: scrollbar-color 0.3s var(--ease-love);
}
.content.is-scrolling,
.content:hover {
  scrollbar-color: color-mix(in srgb, var(--color-ink-2) 45%, transparent) transparent;
}
.content::-webkit-scrollbar { width: 9px; }
.content::-webkit-scrollbar-track { background: transparent; }
.content::-webkit-scrollbar-thumb {
  background-color: transparent;
  border-radius: 999px;
  border: 2px solid transparent;
  background-clip: padding-box;
  transition: background-color 0.3s var(--ease-love);
}
.content.is-scrolling::-webkit-scrollbar-thumb,
.content:hover::-webkit-scrollbar-thumb {
  background-color: color-mix(in srgb, var(--color-ink-2) 45%, transparent);
}
</style>
