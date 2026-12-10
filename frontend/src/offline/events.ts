import type { OfflineSyncedDetail } from './types';

export const OFFLINE_QUEUED_EVENT = 'cl-offline-queued';
export const OFFLINE_SYNCED_EVENT = 'cl-offline-synced';

/** 离线写被暂存 / 重放完成时广播，视图可据此刷新，避免页面各写一套轮询。 */
export function emitOfflineEvent(name: string, detail: unknown): void {
  if (typeof window === 'undefined') return;
  window.dispatchEvent(new CustomEvent(name, { detail }));
}

export function emitOfflineSynced(detail: OfflineSyncedDetail): void {
  emitOfflineEvent(OFFLINE_SYNCED_EVENT, detail);
}
