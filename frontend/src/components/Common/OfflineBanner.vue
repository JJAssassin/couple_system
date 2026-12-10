<template>
  <teleport to="body">
    <transition name="ob-slide">
      <div
        v-if="visible"
        class="offline-bar"
        :class="{ 'offline-bar--failed': offlineFailedCount > 0 }"
        :role="offlineFailedCount > 0 ? 'alert' : 'status'"
        aria-live="polite"
      >
        <span class="ob-ico" aria-hidden="true">📡</span>
        <span class="ob-text">{{ text }}</span>
        <button v-if="offlineFailedCount > 0 && isOnline" class="ob-retry" type="button" @click="retry">
          重试
        </button>
      </div>
    </transition>
  </teleport>
</template>

<script setup lang="ts">
import { computed } from 'vue';
import { useOnlineStatus } from '@/composables/useOnlineStatus';
import { replayOfflineQueue } from '@/offline/replay';
import { offlineFailedCount, offlinePendingCount, offlineSyncing, retryFailedOfflineOps } from '@/offline/queue';

const { isOnline } = useOnlineStatus();

const visible = computed(
  () => !isOnline.value || offlinePendingCount.value > 0 || offlineFailedCount.value > 0 || offlineSyncing.value,
);

const text = computed(() => {
  if (offlineFailedCount.value > 0) {
    return `${offlineFailedCount.value} 条离线修改未能同步，点「重试」再试一次`;
  }
  if (offlineSyncing.value) {
    return `正在同步 ${offlinePendingCount.value} 条离线修改…`;
  }
  if (!isOnline.value) {
    return offlinePendingCount.value > 0
      ? `当前离线 · ${offlinePendingCount.value} 条修改已暂存，联网后自动同步`
      : '当前离线 · 已缓存的内容仍可查看';
  }
  return `还有 ${offlinePendingCount.value} 条修改等待同步`;
});

async function retry() {
  await retryFailedOfflineOps();
  await replayOfflineQueue();
}
</script>

<style scoped>
.offline-bar {
  position: fixed;
  top: 0;
  left: 0;
  right: 0;
  z-index: 1300;
  display: flex;
  align-items: center;
  gap: 8px;
  /* 顶部安全区用 calc() 包裹，规避 esbuild 压缩删裸 env() 的坑 */
  padding: calc(env(safe-area-inset-top) + 8px) 14px 8px;
  background: linear-gradient(135deg, #ffb74d 0%, #ff8a65 100%);
  color: #2b1416;
  font-size: 13px;
  font-weight: 600;
  line-height: 1.3;
  text-align: center;
  box-shadow: 0 4px 16px -6px rgba(255, 138, 101, 0.5);
}
.offline-bar--failed {
  background: linear-gradient(135deg, #ff9a9e 0%, #f26d7d 100%);
  color: #3a0d13;
}
.ob-ico {
  font-size: 15px;
  flex-shrink: 0;
}
.ob-text {
  flex: 1;
  min-width: 0;
}
.ob-retry {
  flex-shrink: 0;
  border: 1px solid currentColor;
  border-radius: 999px;
  background: transparent;
  color: inherit;
  font: inherit;
  font-size: 12px;
  padding: 3px 10px;
  cursor: pointer;
}
.ob-slide-enter-active,
.ob-slide-leave-active {
  transition:
    transform 0.28s var(--ease-love),
    opacity 0.28s var(--ease-love);
}
.ob-slide-enter-from,
.ob-slide-leave-to {
  transform: translateY(-100%);
  opacity: 0;
}
:global(.reduce-motion .ob-slide-enter-active),
:global(.reduce-motion .ob-slide-leave-active) {
  transition: none;
}
</style>
