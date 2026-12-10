<template>
  <aside class="sidebar" :class="{ collapsed: !expanded }">
    <!-- 外观层：宽度在 72 ⇄ 240 之间「真实变化」，而不是把 240px 的盒子裁一刀。
         所以收起态是一条圆角 / 边框 / 阴影都完整的独立窄条，
         不再是「右缘被切断的半截面板」。 -->
    <div class="side-bg" aria-hidden="true"></div>

    <!-- 交互 + 内容层：恒定 240px 设计宽，收起只做 clip-path 裁切（合成层、零重排），
         因此内部布局在收起 / 展开之间逐帧不动 → 不再抖动。
         clip-path 同时限定命中测试范围：收起态只有左侧 72px 窄条能触发展开，
         不会误触到右侧内容区（所以无需再给 .sidebar 挂 overflow:hidden）。 -->
    <div
      class="side-panel"
      @mouseenter="hovered = true"
      @mouseleave="hovered = false"
      @focusin="hovered = true"
      @focusout="onFocusOut"
    >
      <div class="brand">
        <span class="brand-mark"><Heart :size="18" :stroke-width="1.8" /></span>
        <Transition name="txt-fade">
          <GradientText v-if="expanded" tag="span" class="brand-name">我们的小世界</GradientText>
        </Transition>
        <Transition name="txt-fade">
          <button v-if="expanded" class="bell" v-ripple @click="togglePanel" title="消息" aria-label="消息">
            <Mail :size="18" :stroke-width="1.8" />
            <span v-if="unread > 0" class="badge">{{ unread > 99 ? '99+' : unread }}</span>
          </button>
        </Transition>
      </div>

      <div v-if="partner.status?.isBound && partner.status.partner" class="partner-chip">
        <!-- 2026-12：原用 HeartHandshake（两手合成心形），在 14px 下与上方品牌标 Heart
             几乎无法区分 —— 收起态侧栏里两个心形上下相邻，视觉重复且语义含混。
             换成 Link2：「已绑定」表达的是「连接」而非「爱」，与品牌心形各司其职。 -->
        <Link2 :size="14" :stroke-width="1.8" />
        <Transition name="txt-fade">
          <span v-if="expanded">已绑定 {{ partner.status.partner.nickName }}</span>
        </Transition>
        <PresenceBadge v-if="expanded" />
      </div>

      <transition name="panel-pop">
        <div v-if="panelOpen" class="panel">
          <div class="panel-head">
            <button class="ph-title" @click="goMessage">消息通知</button>
            <div class="ph-right">
              <button v-if="unread > 0" class="ph-all" @click="markAllRead">全部已读</button>
              <button class="close" @click="panelOpen = false" aria-label="关闭消息面板">×</button>
            </div>
          </div>
          <div v-if="loading" class="skeleton">加载中…</div>
          <div v-else-if="!messages.length" class="empty">还没有新消息 · 去和 TA 说句话吧</div>
          <ul v-else ref="msgList" class="msg-list" role="list">
            <li
              v-for="m in messages"
              :key="m.id"
              :class="[{ unread: !m.isRead }, { dismissed: dismissId === m.id }]"
              role="button"
              tabindex="0"
              :aria-label="`${m.title}${m.isRead ? '' : '（未读）'}，回车标记为已读`"
              @click="markRead(m)"
              @keydown.enter.prevent="markRead(m)"
              @keydown.space.prevent="markRead(m)"
              @touchstart.passive="onSwipeStart(m, $event)"
              @touchend="onSwipeEnd(m, $event)"
            >
              <div class="mt">{{ m.title }}</div>
              <div class="mc">{{ m.content }}</div>
              <div class="md">{{ fmt(m.createTime) }}</div>
              <span class="swipe-hint">← 滑动标记已读</span>
            </li>
          </ul>
        </div>
      </transition>

      <nav>
        <!-- 2026-12 信息架构升级：16 个导航项原本是同级平铺的一长列，
             扫视时要逐个读图标才能定位；现按「记录 / 互动 / 账本」三组归类，
             组标题仅在展开态出现（收起态退化为一条发丝分隔线，不占高度），
             16 个 .nav-item / .lbl 的数量与类名契约保持不变。 -->
        <template v-for="group in navGroups" :key="group.key">
          <div class="nav-group" :class="{ 'nav-group--first': group.first }">
            <Transition name="txt-fade">
              <span v-if="expanded" class="nav-group-label">{{ group.label }}</span>
            </Transition>
            <span v-if="!expanded" class="nav-group-rule" aria-hidden="true"></span>
          </div>
          <router-link
            v-for="item in group.items"
            :key="item.to"
            :to="item.to"
            class="nav-item"
            v-ripple
            :aria-label="item.label"
            @click="hapticForAction('tap'); onClickNav"
          >
            <span class="ico"><component :is="item.icon" :size="20" :stroke-width="1.8" /></span>
            <Transition name="txt-fade">
              <span v-if="expanded" class="lbl">{{ item.label }}</span>
            </Transition>
            <span v-if="badgeMap[item.to]" class="nbadge" :class="badgeMap[item.to]!.type">
              <template v-if="badgeMap[item.to]!.type === 'count'">{{ badgeMap[item.to]!.value }}</template>
            </span>
          </router-link>
        </template>
      </nav>
    </div>
  </aside>
</template>
<script setup lang="ts">
import { ref, computed, watch, onMounted, onUnmounted, nextTick } from 'vue';
import { gsap } from 'gsap';
import { Mail, Heart, Link2 } from 'lucide-vue-next';
import { useRouter } from 'vue-router';
import api from '@/utils/request';
import type { ApiResult, SystemMessageDto, AnniversaryDto } from '@/types';
import { useRealtime } from '@/composables/useRealtime';
import PresenceBadge from '@/components/Common/PresenceBadge.vue';
import { useSettingStore } from '@/store/settingStore';
import { useNotifyStore } from '@/store/notifyStore';
import { usePartnerStore } from '@/store/partnerStore';
import { hapticForAction } from '@/composables/useHaptic';
import GradientText from '@/components/Common/GradientText.vue';
import * as msgApi from '@/api/message';

/* collapsed = true → 收起的 72px 图标栏，悬停/聚焦时展开 240px；
   collapsed = false → 常驻展开（移动端抽屉、无悬停能力的触摸设备）。 */
const props = withDefaults(defineProps<{ collapsed?: boolean }>(), { collapsed: false });
const emit = defineEmits<{ (e: 'navigated'): void }>();

const router = useRouter();
const partner = usePartnerStore();
const { partnerOnline, connState, onSync } = useRealtime();

const unread = ref(0);
const nearSoon = ref(0); // 7 天内临近的纪念日数量
const messages = ref<SystemMessageDto[]>([]);
const panelOpen = ref(false);
const loading = ref(false);
const msgList = ref<HTMLElement>();
const dismissId = ref<number | null>(null);
const setting = useSettingStore();
const notify = useNotifyStore();
// 审计 F-12：未读角标不再 60s 定时轮询，改为 SignalR 事件 + 重连/回前台补一次。
let stopConnWatch: (() => void) | undefined;
function onVisible() {
  if (!document.hidden) {
    void refreshUnread();
    void refreshNear();
  }
}

/* 悬停 / 键盘焦点进入 → 临时展开。消息面板打开时同样保持展开，
   否则面板会被挤在 72px 窄条里无法阅读。 */
const hovered = ref(false);
const expanded = computed(() => !props.collapsed || hovered.value || panelOpen.value);

/* 焦点移出侧栏（含 Tab 到内容区）时收起；焦点仅在侧栏内部移动则保持不变 */
function onFocusOut(e: FocusEvent) {
  const next = e.relatedTarget as Node | null;
  const root = e.currentTarget as HTMLElement | null;
  if (!next || !root?.contains(next)) hovered.value = false;
}

/* 导航分组与标题现在来自单一数据源 config/nav.ts（2026-12 收敛）：
   侧栏与面包屑共用同一份「路由 → 中文标题」映射，不再各自维护。 */
import { NAV_GROUPS } from '@/config/nav';
const navGroups = NAV_GROUPS;

function fmt(s: string) {
  const d = new Date(s);
  return `${d.getMonth() + 1}/${d.getDate()} ${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`;
}
async function refreshUnread() {
  try {
    const { data } = await api.get('/message/unread/count');
    unread.value = (data as ApiResult<number>).data;
  } catch { /* 忽略 */ }
}
// 临近纪念日（7 天内）数量，用于「纪念日」导航项红点提醒
async function refreshNear() {
  try {
    const { data } = await api.get('/home/nearestanniversary', { params: { take: 5 } });
    const list = (data as ApiResult<AnniversaryDto[]>).data ?? [];
    nearSoon.value = list.filter((a) => (a.daysLeft ?? 999) <= 7).length;
  } catch { /* 忽略 */ }
}
// 导航项角标：消息未读数（数字）、纪念日临近（小红点）
const badgeMap = computed<Record<string, { type: 'count' | 'dot'; value?: string } | null>>(() => ({
  '/message': unread.value > 0
    ? { type: 'count', value: unread.value > 99 ? '99+' : String(unread.value) }
    : null,
  '/anniversary': nearSoon.value > 0 ? { type: 'dot' } : null,
}));
async function togglePanel() {
  panelOpen.value = !panelOpen.value;
  if (panelOpen.value) {
    loading.value = true;
    try {
      const { data } = await api.get('/message/list', { params: { page: 1, pageSize: 20 } });
      messages.value = (data as ApiResult<{ items: SystemMessageDto[] }>).data.items;
      await nextTick();
      animateList();
    } finally {
      loading.value = false;
    }
  }
}
function animateList() {
  if (!msgList.value || setting.reduceMotion) return;
  const items = msgList.value.querySelectorAll('li');
  if (items.length) {
    gsap.fromTo(
      items,
      { opacity: 0, y: 8 },
      { opacity: 1, y: 0, duration: 0.3, ease: 'power2.out', stagger: 0.04 }
    );
  }
}
function onClickNav() {
  emit('navigated');
}
function goMessage() {
  panelOpen.value = false;
  router.push('/message');
}
async function markAllRead() {
  if (unread.value === 0) return;
  try {
    await msgApi.readAll();
    messages.value.forEach((m) => (m.isRead = true));
    await refreshUnread();
    notify.success('已全部标记为已读');
  } catch { /* 忽略 */ }
}
async function markRead(m: SystemMessageDto) {
  if (m.isRead) return;
  try {
    await msgApi.readMessage(m.id);
    m.isRead = true;
    await refreshUnread();
  } catch { /* 忽略 */ }
}

/* 触摸滑动标记已读 */
let sx = 0;
function onSwipeStart(_m: SystemMessageDto, e: TouchEvent) {
  sx = e.touches[0].clientX;
}
function onSwipeEnd(m: SystemMessageDto, e: TouchEvent) {
  const dx = e.changedTouches[0].clientX - sx;
  if (dx < -60 && !m.isRead) {
    dismissId.value = m.id;
    setTimeout(() => {
      dismissId.value = null;
      markRead(m);
    }, 220);
  }
}

onMounted(() => {
  refreshUnread();
  refreshNear();
  onSync('message', refreshUnread); // 服务端提醒实时推送：即时刷新未读角标，不再依赖被动轮询
  onSync('anniversary', refreshNear); // 纪念日增删/临近变化 → 即时刷新红点
  partner.load();
  // 断线期间服务端发出的信号收不到：重连成功后补一次全量刷新，避免角标长期滞后。
  stopConnWatch = watch(connState, (state) => {
    if (state === 'connected') {
      void refreshUnread();
      void refreshNear();
    }
  });
  document.addEventListener('visibilitychange', onVisible);
});
onUnmounted(() => {
  stopConnWatch?.();
  document.removeEventListener('visibilitychange', onVisible);
});
</script>
<style scoped>
/* ============================================================================
   浮动面板侧边栏（Floating Sidebar）· 两层结构
   ── .side-bg     外观层：宽度真实变化 72 ⇄ 240，圆角 / 边框 / 阴影完整贴合可见边缘
   ── .side-panel  内容层：恒定 240px，收起只做 clip-path 裁切（合成层、零重排）
   这样收起态是一条「独立的圆角窄条」，而不是被裁掉右半截的 240px 面板。
   ========================================================================== */
.sidebar {
  --side-inset: 16px;   /* 四边浮动边距 */
  --side-w-min: 72px;   /* 收起宽度 */
  --side-w-max: 240px;  /* 展开宽度 */
  --side-pad-x: 16px;
  /* 低透明度柔和投影（暖可可调，与设计系统的暖中性一致） */
  --side-shadow: 0 12px 32px -12px rgba(122, 100, 98, 0.16), 0 4px 12px -4px rgba(122, 100, 98, 0.08);
  --side-shadow-open: 0 18px 44px -16px rgba(122, 100, 98, 0.22), 0 6px 16px -6px rgba(122, 100, 98, 0.10);

  /* 纯定位盒：不画背景 / 边框 / 阴影，也不设 overflow:hidden——
     外观交给 .side-bg（真实几何），裁切交给 .side-panel（clip-path）。 */
  position: relative;
  width: var(--side-w-max);
  /* 高度锁定为父容器（桌面 fixed 浮层 / 移动 .drawer）的确定高度，而非 min-height:100dvh——
     否则内容超长时 sidebar 会被撑高、超出抽屉视口，nav 反而不触发滚动、底部「设置」被裁到视口外不可达。
     配合 nav{flex:1;overflow-y:auto} 让导航在固定高度内滚动；底部 env(safe-area-inset-bottom) 内边距
     保证最后一项「设置」停在 Home Indicator 之上。 */
  height: 100%;
  /* 盒子宽 240px 会盖住右侧内容区（占位槽只有 104px）→ 整个盒子不接收指针事件，
     只由 .side-panel（且受 clip-path 约束）接管，避免挡住内容区的点击。 */
  pointer-events: none;
}

/* ── 外观层 ─────────────────────────────────────────────────────────────────
   绝对定位的空元素：宽度变化只重绘它自己（无子节点重排），代价远低于「容器宽度动画」
   （后者会逐帧重排 17 个导航项 → 掉帧）。缓动用 easeOutQuint，展开收尾顺滑。 */
.side-bg {
  position: absolute;
  left: 0; top: 0; bottom: 0;
  width: var(--side-w-max);
  background: var(--color-surface);
  border: 1px solid var(--color-border);
  border-radius: var(--radius-xl); /* 20px */
  box-shadow: var(--side-shadow);
  transition: width 260ms cubic-bezier(0.22, 1, 0.36, 1), box-shadow 240ms ease-out;
}
.sidebar.collapsed .side-bg { width: var(--side-w-min); }
/* 展开态投影升一档，强化「浮起」层次 */
.sidebar:not(.collapsed) .side-bg { box-shadow: var(--side-shadow-open); }

/* ── 内容层 ─────────────────────────────────────────────────────────────────
   恒定 240px 设计宽（内部布局在收起 / 展开之间完全不重排 → 不抖动）；
   1px 透明边框保持与旧版完全一致的盒模型（内容区 240−2−32=206px），
   使图标列 / 文字的既有对位不发生 1px 位移。 */
.side-panel {
  position: absolute;
  left: 0; top: 0; bottom: 0;
  width: var(--side-w-max);
  display: flex; flex-direction: column;
  padding: calc(16px + env(safe-area-inset-top)) var(--side-pad-x) calc(16px + env(safe-area-inset-bottom));
  border: 1px solid transparent;
  pointer-events: auto;
  /* 收起 = 从右侧裁掉 168px 只留左侧 72px 图标列。clip-path 走合成层、不重排；
     will-change 常驻，避免动画结束后图层降级导致的文字重栅格化闪烁。 */
  clip-path: inset(0 0 0 0);
  transition: clip-path 260ms cubic-bezier(0.22, 1, 0.36, 1);
  will-change: clip-path;
}
.sidebar.collapsed .side-panel { clip-path: inset(0 168px 0 0); }

/* 降低动态偏好：宽度与裁切都瞬时切到终态，不播放过渡（无障碍 & 防晕）。
   终态本身即「收起 = 72px 窄条 / 展开 = 240px 完整面板」，不依赖动画时长。 */
@media (prefers-reduced-motion: reduce) {
  .side-bg, .side-panel { transition: none; }
}
.reduce-motion .side-bg,
.reduce-motion .side-panel { transition: none; }

/* 内部内容锁宽到展开宽度：内容层宽度恒定不变，
   子项（图标列 / 文字列）横向位置因此在收起与展开之间完全一致，不再逐帧重排。 */
.side-panel > .partner-chip,
.side-panel > nav { width: var(--side-w-max); }
/* .brand 不锁宽：自适应内容盒（flex 列默认 stretch），
   否则 240px 会溢出内容盒、把 margin-left:auto 顶到最右的 bell（信封按钮）裁掉右侧 */

/* 桌面 / 平板：脱离内容流浮在内容之上（占位由 AppShell 的 .side-slot 负责，
   因此悬停展开时内容区不回流）。四边 16px 边距由 inset 实现。 */
.sidebar.shell-side {
  position: fixed;
  top: var(--side-inset);
  bottom: var(--side-inset);
  left: var(--side-inset);
  height: auto;
  z-index: 60;
}

/* 暗色：深底需要更实的阴影才能与背景拉开层次 */
html.dark .sidebar {
  --side-shadow: 0 14px 34px -14px rgba(0, 0, 0, 0.55), 0 4px 12px -4px rgba(0, 0, 0, 0.40);
  --side-shadow-open: 0 20px 48px -16px rgba(0, 0, 0, 0.62), 0 6px 18px -6px rgba(0, 0, 0, 0.45);
}

/* 文字延迟淡入：宽度先展开，文字延迟 80ms 随后浮现（缓出） */
.txt-fade-enter-active { transition: opacity 200ms ease-out 80ms; }
.txt-fade-leave-active { transition: opacity 120ms ease-out; }
.txt-fade-enter-from,
.txt-fade-leave-to { opacity: 0; }

/* 导航区独立滚动：17 个导航项在矮屏/横屏/大字体下会超出视口高度，
   固定 brand + partner-chip 在顶部，nav 在剩余空间内滚动；
   .side-panel 已设底部 env(safe-area-inset-bottom) 内边距，保证最后一项「设置」不被 Home Indicator 遮挡 */
nav {
  flex: 1 1 auto;
  min-height: 0;
  /* overflow-x 必须显式 clip：只写 overflow-y 时，规范会把 overflow-x 也算成 auto，
     任何横向溢出（例如导航项 hover 位移 2px 被计入滚动区）都会冒出「横向滚动条闪烁」。
     纵向保留 auto 供滚动。 */
  overflow: clip auto;
  -webkit-overflow-scrolling: touch;
  overscroll-behavior: contain;
  padding-bottom: 8px;
  /* 滚动条常驻占位（gutter）→ 出现/消失时导航列不会左右跳动；
     滚动条本体默认完全透明（收起态 72px 窄条里也保持不可见），悬停导航区时才淡入。 */
  scrollbar-gutter: stable;
  scrollbar-width: thin;
  scrollbar-color: transparent transparent;
  transition: scrollbar-color 220ms var(--ease-love);
}
nav:hover { scrollbar-color: color-mix(in srgb, var(--color-ink-2) 38%, transparent) transparent; }
nav::-webkit-scrollbar { width: 5px; }
nav::-webkit-scrollbar-track { background: transparent; }
nav::-webkit-scrollbar-thumb {
  background-color: transparent;
  border-radius: 999px;
  transition: background-color 220ms var(--ease-love);
}
nav:hover::-webkit-scrollbar-thumb { background-color: color-mix(in srgb, var(--color-ink-2) 38%, transparent); }

.brand { display: flex; align-items: center; gap: 10px; padding: 6px 5px 16px; }
/* 左内边距 5px：让 34px 的品牌标记与导航图标列（20px 列 + 12px 内距）同心，
   收起态下品牌行与下方图标列共一条中轴 */
.brand-mark {
  display: inline-flex; align-items: center; justify-content: center;
  width: 34px; height: 34px; border-radius: 10px; flex: 0 0 auto;
  color: var(--color-on-primary); background: linear-gradient(135deg, var(--color-rose) 0%, var(--color-rose-vivid) 100%);
}
.brand-name { font-weight: 600; font-size: 14px; color: var(--color-ink); letter-spacing: 0.01em; white-space: nowrap; }

.partner-chip {
  display: flex; align-items: center; gap: 6px; margin: 0 0 12px; padding: 0 10px;
  /* 固定高度：收起态只留图标时高度不变 → 展开/收起不会把下方导航整体上下推 */
  height: 32px;
  border-radius: 10px; font-size: 12px; color: var(--color-rose-text);
  background: var(--color-rose-soft);
  white-space: nowrap; overflow: hidden;
  transition: background-color 220ms var(--ease-love), transform 220ms var(--ease-love);
}
/* 收起态：玫瑰底会随 240px 宽度一起被裁成「半截药丸」，改为透明底 + 玫红心形，
   只留一枚状态图标，与图标列的视觉语言一致。
   translateX(5px) 使心形与导航图标列同心（合成层位移，不做 padding 布局动画）。 */
.sidebar.collapsed .partner-chip { background: transparent; transform: translateX(5px); }

.bell {
  margin-left: auto; position: relative; border: none; background: none;
  cursor: pointer; color: var(--color-ink-2); display: flex; align-items: center;
  padding: 6px; border-radius: 10px; transition: color var(--dur-micro) var(--ease-love), background-color var(--dur-micro) var(--ease-love);
}
.bell::before { content: ''; position: absolute; inset: -5px; border-radius: inherit; }
.bell:hover { color: var(--color-rose-text); background: var(--color-rose-soft); }
.badge {
  position: absolute; top: 2px; right: 4px; background: var(--color-rose); color: var(--color-on-primary);
  font-size: 10px; line-height: 1; padding: 2px 5px; border-radius: 10px; font-family: var(--font-mono);
  animation: badgePulse 1.8s var(--ease-love) infinite;
}
@keyframes badgePulse {
  0%, 100% { box-shadow: 0 0 0 0 rgba(255, 111, 125, 0.45); }
  50% { box-shadow: 0 0 0 5px rgba(255, 111, 125, 0); }
}
.reduce-motion .badge { animation: none; }

.panel {
  position: absolute; top: 76px; left: 8px; right: 8px; width: auto; max-height: 70vh; overflow: auto;
  background: var(--color-surface); border-radius: var(--radius-lg); padding: 6px; z-index: 60;
  border: 1px solid var(--color-border);
  box-shadow: var(--shadow-float);
  transform-origin: top right;
}
.panel-pop-enter-active { transition: opacity 0.24s var(--ease-love), transform 0.24s var(--ease-love); }
.panel-pop-leave-active { transition: opacity 0.18s ease, transform 0.18s ease; }
.panel-pop-enter-from,
.panel-pop-leave-to { opacity: 0; transform: translateY(-8px) scale(0.96); }
.panel-head { display: flex; justify-content: space-between; align-items: center; padding: 10px 12px; border-bottom: 1px solid var(--color-border); }
.ph-title {
  border: none; background: none; cursor: pointer; padding: 0;
  font-family: var(--font-mono); font-size: 0.72rem; font-weight: 500; letter-spacing: 0.08em;
  text-transform: uppercase; color: var(--color-ink-2); transition: color var(--dur-micro);
}
.ph-title:hover { color: var(--color-rose-text); }
.ph-right { display: flex; align-items: center; gap: 8px; }
.ph-all {
  position: relative; border: none; background: var(--color-rose-soft); color: var(--color-rose-text);
  font-size: 11px; padding: 3px 8px; border-radius: 999px; cursor: pointer; transition: background-color var(--dur-micro), color var(--dur-micro), transform var(--dur-micro);
}
.ph-all::before { content: ''; position: absolute; inset: -12px; border-radius: inherit; }
.ph-all:active { transform: scale(0.95); }
.close { position: relative; border: none; background: none; font-size: 18px; cursor: pointer; color: var(--color-ink-3); }
.close::before { content: ''; position: absolute; inset: -6px; border-radius: inherit; }
.msg-list { list-style: none; margin: 6px 0 0; padding: 0; }
.msg-list li {
  position: relative; overflow: hidden;
  padding: 10px 12px; margin-bottom: 6px; border-radius: 10px; cursor: pointer;
  background: var(--color-surface-2);
  transition: opacity 0.22s ease, transform 0.22s var(--ease-love);
}
.msg-list li.unread { background: var(--color-rose-soft); }
/* 键盘可达：消息项是 role=button + tabindex=0。但 .panel 有 overflow:auto，
   全局 :focus-visible 的 2px **外**描边会被滚动容器裁掉 → 改内缩，
   保证键盘用户始终看得见焦点环（颜色仍是全局玫瑰环，只是由外改内）。 */
.msg-list li:focus-visible { outline-offset: -2px; }
.msg-list li.dismissed { opacity: 0; transform: translateX(-40px); }
.swipe-hint {
  position: absolute; right: 10px; top: 50%; transform: translateY(-50%);
  font-size: 10px; color: var(--color-ink-3); opacity: 0; pointer-events: none;
  transition: opacity var(--dur-micro);
}
html:not(.reduce-motion) .msg-list li.unread:active .swipe-hint { opacity: 0.8; }
.mt { font-weight: 500; color: var(--color-ink); }
.mc { color: var(--color-ink-2); font-size: 13px; margin-top: 2px; }
.md { color: var(--color-ink-3); font-size: 11px; margin-top: 4px; font-family: var(--font-mono); }

/* ── 导航分组标题（2026-12 新增）─────────────────────────────────────────
   展开态：一行 11px 的弱化小标题，与下方 14px 导航项形成「组 > 项」两级层级；
   收起态：退化为一条 24px 宽的发丝分隔线（居中于图标列），不占额外高度。 */
.nav-group {
  display: flex; align-items: center;
  height: 28px; padding: 0 12px;
}
.nav-group--first { height: 0; padding: 0; overflow: hidden; }
.nav-group-label {
  font-size: 11px; font-weight: 600; letter-spacing: 0.06em;
  color: var(--color-ink-3); white-space: nowrap;
}
.nav-group-rule {
  display: block; width: 24px; height: 1px; margin: 0 auto;
  background: var(--color-border);
}
.sidebar.collapsed .nav-group { padding: 0; justify-content: center; }

.nav-item {
  display: flex; align-items: center; gap: 12px; padding: 10px 12px; border-radius: 12px;
  color: var(--color-ink-2); text-decoration: none; font-size: 14px; position: relative;
  /* 全程只动「合成友好」属性：颜色 / 底色 / 描边（绘制类）+ clip-path / transform（合成层、零重排）。
     不给本项加任何 hover 位移 —— 原 translateX(2px) 已移除：
     ① 鼠标划过整列时每行依次弹跳 2px = 抖动；
     ② 位移被计入 nav 的滚动区（scrollWidth 230→232），触发横向滚动条随悬停出现/消失 = 闪烁。 */
  clip-path: inset(0 0 0 0 round 12px);
  transition: color var(--dur-pop) var(--ease-love), background-color var(--dur-pop) var(--ease-love),
              box-shadow var(--dur-pop) var(--ease-love),
              clip-path 260ms cubic-bezier(0.22, 1, 0.36, 1),
              transform 260ms cubic-bezier(0.22, 1, 0.36, 1);
}
/* 收起态：整行 230px 的底色（hover / 激活）会被裁在 72px 处「拦腰切断」→
   把行本身裁成一枚 44px 圆角药丸（12 + 20 图标 + 12 = 44，正好包住图标列），行底色不再被切断。
   用 clip-path 而不是 width：clip-path / transform 走合成层、零重排，
   避免 16 个导航项逐帧重排造成的掉帧（实测曾出现 ~48ms 单帧缺口）。
   inset 右侧写 calc(100% − 44px) 而非写死像素：导航列宽度受滚动条 gutter 影响，
   百分比随实际宽度自适应，不会在不同平台上错位。
   translateX(-3px) 让药丸在 72px 窄条里左右等距（17/11px → 14/14px）。 */
.sidebar.collapsed .nav-item {
  clip-path: inset(0 calc(100% - 44px) 0 0 round 12px);
  transform: translateX(-3px);
}
/* 悬停反馈改为「底色 + 1px 内描边」：视觉上仍是明确的一档抬升，但零几何位移 */
.nav-item:hover {
  color: var(--color-ink);
  background: var(--color-surface-2);
  box-shadow: inset 0 0 0 1px var(--color-border);
}
.nav-item:active { background: var(--color-rose-soft); color: var(--color-rose-text); }
/* 激活态：模块身份证色浅底 + 主色文字 + 左侧 3px 身份证强调条。
   身份光取自 AppShell 根节点的 [data-module]（= 当前路由模块），
   所以「哪一项亮、亮什么色」永远自洽 —— 当前页是日记就亮日记蓝，是记账就亮翡翠绿。
   文字仍用玫瑰系：身份证色亮档只有 2.6~3.6:1，够做图形不够做正文（见 global.css 注释）。 */
.nav-item.router-link-active {
  color: var(--color-rose-text);
  background: color-mix(in srgb, var(--module-accent, var(--color-rose)) 12%, transparent);
  font-weight: 600;
}
.nav-item.router-link-active::before {
  content: ''; position: absolute; left: 0; top: 22%; bottom: 22%; width: 3px;
  border-radius: 3px; background: var(--module-accent, var(--color-rose));
  transition: opacity 200ms var(--ease-love), background-color 260ms var(--ease-love);
}
/* 收起成药丸后，贴左缘的 3px 强调条会顶在圆角上 → 收起态隐去，激活态由玫瑰药丸 + 主色图标承担 */
.sidebar.collapsed .nav-item.router-link-active::before { opacity: 0; }
/* flex: 0 0 20px：图标列宽恒定，不被 flex 收缩，展开/收起位置完全一致 */
.ico { width: 20px; flex: 0 0 20px; display: flex; justify-content: center; }
.ico :deep(svg) { color: currentColor; }
/* line-height 收紧到 17.5px（< 图标 20px）：展开态导航项高度仍为 40px，
   与收起态一致 —— 否则标签行高会把每项撑到 42.4px，整列被"拉长"、第 16 项下移 36px */
.lbl { white-space: nowrap; line-height: 1.25; }
.nbadge {
  position: absolute; top: 7px; z-index: 2;
  display: inline-flex; align-items: center; justify-content: center;
  /* right 32px：导航列锁宽 240px 会溢出内容盒，面板右缘（border-box）在内容右缘外 16px，
     角标右缘落在 240px 处 —— 距面板描边约 15px，与 16px 内容内距对齐，
     不再像 right:18px 那样几乎贴着面板右缘。 */
  right: 32px;
}
.nbadge.count {
  min-width: 16px; height: 16px; padding: 0 4px; border-radius: 999px;
  background: var(--color-rose); color: var(--color-on-primary); font-size: 10px; line-height: 16px;
  font-family: var(--font-mono); box-shadow: 0 0 0 2px var(--color-surface);
  animation: badgePulse 1.8s var(--ease-love) infinite;
}
.nbadge.dot {
  width: 9px; height: 9px; border-radius: 9999px; background: var(--color-rose);
  box-shadow: 0 0 0 2px var(--color-surface); animation: badgePulse 1.8s var(--ease-love) infinite;
}
.reduce-motion .nbadge { animation: none; }
/* 收起 72px 轨道：导航列仍按 240px 布局，right 锚定的角标整颗落在可见区（72px）之外，
   未读提醒会被裁掉 → 收起态改锚到图标右上角（图标列恒定 12 + 20px） */
.sidebar.collapsed .nbadge { right: auto; left: 22px; top: 4px; }
</style>
