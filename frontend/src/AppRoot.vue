<template>
  <!-- 路由过渡：keyed 容器在每次导航重建并触发入场淡入。
       仅用 opacity（绝不用 transform/filter），以免创建 containing block
       破坏页面内 position:fixed 元素（如 Album 移动端底部固定上传栏）。
       内部页面可是多根组件（loading 骨架 v-if/v-else），不受影响。 -->
  <router-view v-slot="{ Component, route }">
    <!-- 页面转场：进出都做 opacity 淡入淡出（绝不用 transform/filter，避免破坏 position:fixed 子元素）。
         out-in 让旧页先淡出、新页再淡入，导航更有"过渡感"；appear 保留首屏入场淡入。 -->
    <!-- 路由容器：不再用 <transition> 包 <Suspense>（out-in+appear 与异步组件 resolve 的
         时序竞争会把整页卡在 opacity:0 白屏；骨架屏已承担 chunk 加载期的视觉承接）。
         页面内部入场动画由各页 useStaggerEnter / 页面级转场自行负责。 -->
    <div class="route-fade" :key="route.path + ':' + retryNonce">
      <ErrorBoundary @retry="onRetry">
        <!-- 路由懒加载 chunk 期间显示品牌骨架屏，消除切换空白闪跳；
             页面挂载后由各页自身的 v-if="loading" 骨架屏接管数据等待 -->
        <Suspense>
          <component :is="Component" />
          <template #fallback>
            <div class="route-skeleton">
              <IndSkeleton variant="hero" :rows="3" />
            </div>
          </template>
        </Suspense>
      </ErrorBoundary>
    </div>
  </router-view>
  <GlobalLoadingBar />
  <Onboarding />
  <HeartBurstLayer />
  <PartnerActivityToast />
  <FestivalEgg />
  <PwaInstallPrompt />
  <AppUpdatePrompt />
  <AnniversaryReminder />
  <RealtimeBanner />

  <!-- 原生首次启动引导：APK 内 WebView 无法预知后端地址，首次打开引导填写服务器地址 -->
  <teleport to="body">
    <transition name="svr-fade">
      <div v-if="showServerSetup" class="svr-mask">
        <div class="svr-card">
          <div class="svr-ico">💞</div>
          <div class="svr-title">设置服务器地址</div>
          <p class="svr-tip">
            在手机上使用需要填写情侣后端地址：<br />
            域名（如 https://love.example.com）或电脑局域网地址（如 http://192.168.1.50:5199）。
          </p>
          <input
            v-model="serverSetupInput"
            class="svr-input"
            placeholder="https:// 或 http://192.168.1.50:5199"
            @keyup.enter="confirmServerSetup"
          />
          <NButton type="primary" block :loading="serverSetupSaving" @click="confirmServerSetup">保存并继续</NButton>
        </div>
      </div>
    </transition>
  </teleport>

  <!-- 屏幕阅读器状态播报区（WCAG 4.1.3 Status Messages）：与视觉 message 同步，但不抢占焦点 -->
  <div class="sr-only" aria-live="polite" aria-atomic="true">{{ notify.polite }}</div>
  <div class="sr-only" role="alert" aria-live="assertive" aria-atomic="true">{{ notify.assertive }}</div>
</template>
<script setup lang="ts">
import { useMessage, useNotification } from 'naive-ui';
import { ref, watch } from 'vue';
import { useRouter } from 'vue-router';
import { initPush, teardownPush } from '@/utils/push';
import { getServerBase, setServerBase, isNative } from '@/config/server';
import { NButton } from 'naive-ui';
import { useSettingStore } from '@/store/settingStore';
import { useAuthStore } from '@/store/authStore';
import { bindNotify, useNotifyStore } from '@/store/notifyStore';
import { usePwa } from '@/composables/usePwa';
import { useSwipeBack } from '@/composables/useSwipeBack';
import { useOfflineSync } from '@/composables/useOfflineSync';
import { useRealtime } from '@/composables/useRealtime';
import { replayOfflineQueue } from '@/offline/replay';
import Onboarding from '@/components/Onboarding.vue';
import HeartBurstLayer from '@/components/Common/HeartBurstLayer.vue';
import PartnerActivityToast from '@/components/Common/PartnerActivityToast.vue';
import FestivalEgg from '@/components/Common/FestivalEgg.vue';
import PwaInstallPrompt from '@/components/Common/PwaInstallPrompt.vue';
import AppUpdatePrompt from '@/components/Common/AppUpdatePrompt.vue';
import AnniversaryReminder from '@/components/Common/AnniversaryReminder.vue';
import GlobalLoadingBar from '@/components/Common/GlobalLoadingBar.vue';
import ErrorBoundary from '@/components/Common/ErrorBoundary.vue';
import RealtimeBanner from '@/components/Common/RealtimeBanner.vue';
import IndSkeleton from '@/components/industrial/IndSkeleton.vue';

// 必须在 <n-message-provider> / <n-notification-provider> 之下调用，
// 因此本组件作为 provider 的子节点（见 App.vue）渲染，setup 中才能拿到实例。
useSettingStore().hydrate();
bindNotify(useMessage(), useNotification());
// 状态播报：与视觉 message 镜像到隐藏 aria-live 区域（见模板底部）
const notify = useNotifyStore();
const router = useRouter();

// PWA：VitePWA 自动注册 SW；本处只初始化安装引导 + 后台系统通知
const pwa = usePwa();
pwa.init();
pwa.setupNotifications();

// 移动端：左边缘右滑返回上一页
useSwipeBack();

// 阶段一 2.4：网络恢复 / 页面重新可见时自动重放离线写队列
useOfflineSync();

// 阶段二 3.1：路由级「对方正在看」+ 页面可见性驱动的在线/离开。
// 只发模块与页面名，不携带任何正文；页面不可见时立即清除同页提示。
const presence = useRealtime();
router.afterEach((to) => {
  presence.setViewing(String(to.name ?? to.path));
});
if (typeof document !== 'undefined') {
  document.addEventListener('visibilitychange', () => {
    presence.setPresenceState(document.hidden ? 'away' : 'online');
    if (document.hidden) presence.setViewing(null);
  });
}


// 路由级错误边界：页面渲染抛错时由 ErrorBoundary 显示友好页而非白屏。
// retryNonce 变化会强制重建当前路由组件（重置边界 + 重新拉取数据）。
const retryNonce = ref(0);
function onRetry() {
  retryNonce.value++;
}

// 原生壳首次启动：若尚未配置服务器地址，弹出引导（避免在不知道后端在哪的情况下白屏）。
const showServerSetup = ref(false);
const serverSetupInput = ref('');
const serverSetupSaving = ref(false);
if (isNative() && !getServerBase()) {
  showServerSetup.value = true;
}
async function confirmServerSetup() {
  const v = serverSetupInput.value.trim();
  if (!v) {
    notify.assertive = '请填写服务器地址';
    return;
  }
  serverSetupSaving.value = true;
  try {
    setServerBase(v);
    showServerSetup.value = false;
    notify.polite = '已连接到服务器';
  } finally {
    serverSetupSaving.value = false;
  }
}

// 原生 WebView / 普通刷新兜底：重载后内存 accessToken 丢失，但 HttpOnly Cookie cl_rt 仍在，
// 启动即静默调 /auth/refresh 续期，避免路由守卫把已登录用户误踢回登录框（评审 #2）。
// 与路由守卫共享同一次请求（store 内的单例 promise），因此两条路径不会重复打刷新接口；
// 此处不 await，避免阻塞首屏渲染——首屏 URL 若需鉴权，守卫会 await 同一个 promise。
void useAuthStore().ensureSession();

// 推送通知（阶段一 2.1）：仅原生端生效，Web 端 initPush 内部直接返回 false。
// 必须在登录态就绪后调用 —— 令牌上报接口需要 Authorization。
// 监听 accessToken 变化：登录成功 / 冷启动续期成功 / 退出登录都会触发，
// 从而覆盖「登录后才注册」与「退出后需注销」两个时机。
watch(
  () => useAuthStore().accessToken,
  (token) => {
    if (token) {
      void initPush((path) => router.push(path));
      // 冷启动续期 / 登录成功后也可能有上次遗留队列，立即尝试重放。
      void replayOfflineQueue();
    } else {
      void teardownPush();
    }
  },
  { immediate: true },
);
</script>

<style scoped>
.svr-mask {
  position: fixed; inset: 0; z-index: 1600;
  background: rgba(60, 30, 35, 0.55);
  display: flex; align-items: center; justify-content: center;
  padding: calc(24px + env(safe-area-inset-top)) 24px calc(24px + env(safe-area-inset-bottom));
}
.svr-card {
  width: min(92vw, 380px);
  background: var(--color-surface);
  border: 1px solid var(--color-border);
  border-radius: 20px; padding: 24px 24px; text-align: center;
  box-shadow: 0 24px 60px -16px rgba(0, 0, 0, 0.4);
}
.svr-ico { font-size: 40px; }
.svr-title { margin-top: 10px; font-size: 18px; font-weight: 800; color: var(--color-ink); }
.svr-tip { margin: 12px 0 16px; font-size: 13px; color: var(--color-ink-2); line-height: 1.7; }
.svr-input {
  width: 100%; padding: 11px 12px; margin-bottom: 16px;
  border-radius: var(--radius-md, 10px); border: 1px solid var(--color-border);
  background: var(--color-surface); color: var(--color-ink); font-size: 14px;
  box-sizing: border-box;
}
.svr-input:focus { outline: none; border-color: var(--color-rose); box-shadow: 0 0 0 2px var(--color-rose-soft); }
.svr-fade-enter-active, .svr-fade-leave-active { transition: opacity 0.25s var(--ease-love); }
.svr-fade-enter-from, .svr-fade-leave-to { opacity: 0; }
:global(.reduce-motion .svr-fade-enter-active),
:global(.reduce-motion .svr-fade-leave-active) { transition: none; }
/* 路由懒加载骨架屏容器：与内容区视觉对齐，顶部留白呼应页面标题 */
.route-skeleton {
  width: 100%;
  /* 路由级骨架屏：页面 chunk 加载期间的占位。
     此前写死 720px，与真实内容列（880 主力档）不一致 ——
     骨架先以 720 铺开、内容随后以 880 落位，加载瞬间会横向跳一下。
     改用主力档令牌：12/16 个页面完全对齐；Setting/Stats(720) 与
     Album/Timeline(1100) 仍有 ≤180px 差异，但骨架通常 <300ms 即被替换，
     不为每个路由单独适配（收益不抵维护成本）。 */
  max-width: var(--container-read);
  margin: 0 auto;
  padding: 8px 2px 0;
}
</style>
