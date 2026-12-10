import { onMounted, onUnmounted } from 'vue';
import { OFFLINE_SYNCED_EVENT } from '@/offline/events';
import type { OfflineEntity } from '@/offline/types';

/** 视图级：离线队列重放成功后重新拉取服务端真值，替换临时 id 与乐观值。 */
export function useOfflineSyncRefresh(entity: OfflineEntity, load: () => Promise<void>) {
  function onSynced(event: Event) {
    const detail = (event as CustomEvent<{ entity?: OfflineEntity }>).detail;
    if (detail?.entity === entity) void load();
  }

  onMounted(() => window.addEventListener(OFFLINE_SYNCED_EVENT, onSynced));
  onUnmounted(() => window.removeEventListener(OFFLINE_SYNCED_EVENT, onSynced));
}
