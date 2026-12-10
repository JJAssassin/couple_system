import { onMounted, onUnmounted } from 'vue';
import { replayOfflineQueue } from '@/offline/replay';
import { isOffline, refreshOfflineState } from '@/offline/queue';

/**
 * 全局离线同步挂载点：网络恢复 / 页面重新可见时重放写队列。
 * 放在 AppRoot 调用一次即可，避免每个页面各监听一次 online。
 */
export function useOfflineSync() {
  async function sync() {
    await refreshOfflineState();
    await replayOfflineQueue();
  }

  function onOnline() { void sync(); }
  function onVisible() {
    if (!document.hidden) void sync();
  }

  onMounted(() => {
    window.addEventListener('online', onOnline);
    document.addEventListener('visibilitychange', onVisible);
    // 冷启动时可能已经在线且有上次遗留队列，直接尝试一次。
    if (!isOffline()) void sync();
  });

  onUnmounted(() => {
    window.removeEventListener('online', onOnline);
    document.removeEventListener('visibilitychange', onVisible);
  });

  return { sync };
}
