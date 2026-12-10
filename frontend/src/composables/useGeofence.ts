/**
 * 地理围栏提醒（2.3 / 3.4）：默认关闭，必须用户显式开启。
 *
 * 隐私取舍：
 *  · 围栏坐标只存在本机 localStorage，不上报后端；
 *  · 用 Capacitor LocalNotifications 发本地通知，不经过推送服务器；
 *  · 同一围栏 24 小时内最多提醒一次，避免反复打扰；
 *  · 后台定位显著耗电，UI 必须明确告知，用户随时可关。
 */
import { ref, watch } from 'vue';
import { resolvePlugin } from '@/utils/native';
import { haversineKm } from '@/utils/location';

export interface Geofence {
  id: string;
  name: string;
  latitude: number;
  longitude: number;
  radiusM: number;
}

const ENABLE_KEY = 'cl_geofence_enabled';
const FENCES_KEY = 'cl_geofences';
const LAST_KEY = 'cl_geofence_last';

interface LocalNotificationsPlugin {
  requestPermissions(): Promise<{ display?: 'granted' | 'denied' | 'prompt' }>;
  schedule(options: { notifications: Array<{ id: number; title: string; body: string }> }): Promise<void>;
}
interface GeolocationWatcher {
  watchPosition(options: Record<string, unknown>, cb: (pos: { coords: { latitude: number; longitude: number } }) => void): Promise<{ id: string }>;
  clearWatch(options: { id: string }): Promise<void>;
}

function readJson<T>(key: string, fallback: T): T {
  try {
    const raw = localStorage.getItem(key);
    return raw ? (JSON.parse(raw) as T) : fallback;
  } catch {
    return fallback;
  }
}

export function useGeofence() {
  const enabled = ref(localStorage.getItem(ENABLE_KEY) === '1');
  const fences = ref<Geofence[]>(readJson<Geofence[]>(FENCES_KEY, []));
  const lastFired = ref<Record<string, number>>(readJson<Record<string, number>>(LAST_KEY, {}));
  let watcher: { id: string } | null = null;

  function persist() {
    try {
      localStorage.setItem(ENABLE_KEY, enabled.value ? '1' : '0');
      localStorage.setItem(FENCES_KEY, JSON.stringify(fences.value));
      localStorage.setItem(LAST_KEY, JSON.stringify(lastFired.value));
    } catch { /* 隐私模式下写不进去不影响本次运行 */ }
  }

  async function notify(fence: Geofence) {
    const notifications = await resolvePlugin<LocalNotificationsPlugin>(
      'LocalNotifications', '@capacitor/local-notifications',
    );
    if (!notifications) return;
    const perm = await notifications.requestPermissions();
    if (perm.display !== 'granted') return;
    await notifications.schedule({
      notifications: [{
        id: Date.now() % 2147483647,
        title: '又来到这里啦',
        body: `距离「${fence.name}」不到 ${fence.radiusM} 米`,
      }],
    });
  }

  /** 距离判断纯函数化，便于无定位环境单测。 */
  function checkPosition(latitude: number, longitude: number, now = Date.now()): void {
    for (const fence of fences.value) {
      const distanceM = haversineKm(latitude, longitude, fence.latitude, fence.longitude) * 1000;
      if (distanceM > fence.radiusM) continue;
      const last = lastFired.value[fence.id] ?? 0;
      if (now - last < 24 * 60 * 60 * 1000) continue;
      lastFired.value[fence.id] = now;
      persist();
      void notify(fence);
    }
  }

  async function start() {
    if (watcher) return;
    const geo = await resolvePlugin<GeolocationWatcher>('Geolocation', '@capacitor/geolocation');
    if (!geo) return;
    watcher = await geo.watchPosition(
      { enableHighAccuracy: false, timeout: 10000, maximumAge: 60000 },
      (pos) => checkPosition(pos.coords.latitude, pos.coords.longitude),
    );
  }

  async function stop() {
    if (!watcher) return;
    const geo = await resolvePlugin<GeolocationWatcher>('Geolocation', '@capacitor/geolocation');
    if (geo) await geo.clearWatch({ id: watcher.id });
    watcher = null;
  }

  watch(enabled, (on) => { if (on) void start(); else void stop(); persist(); });

  function addFence(fence: Geofence) {
    fences.value = [...fences.value.filter((f) => f.id !== fence.id), fence];
    persist();
  }
  function removeFence(id: string) {
    fences.value = fences.value.filter((f) => f.id !== id);
    persist();
  }

  return { enabled, fences, addFence, removeFence, checkPosition, start, stop };
}
