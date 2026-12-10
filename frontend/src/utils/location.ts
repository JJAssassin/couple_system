/**
 * 定位与隐私工具（2.3 足迹模块）。
 *
 * 隐私先行：
 *  · 精度分级必须用户显式选择，默认 City（约 11km 网格），绝不默认精确坐标；
 *  · 前端粗化只是第一道，后端 PlaceVisitService 会再次强制粗化；
 *  · Web 端用浏览器定位，原生端优先 Capacitor Geolocation（在线模式走全局插件注册中心）；
 *  · 反地理编码失败时静默降级：坐标仍可保存，地名留空，不让离线打卡失败。
 */
import { resolvePlugin } from '@/utils/native';
import type { LocationPrecision } from '@/types';

export interface CoarsePosition {
  latitude: number;
  longitude: number;
  accuracyM: number;
  timestamp: number;
}

interface GeolocationPlugin {
  getCurrentPosition(options?: { enableHighAccuracy?: boolean; timeout?: number; maximumAge?: number }): Promise<{
    coords: { latitude: number; longitude: number; accuracy?: number };
    timestamp: number;
  }>;
  watchPosition(options?: Record<string, unknown>, callback?: (p: unknown) => void): Promise<{ id: string }>;
  clearWatch(options: { id: string }): Promise<void>;
  checkPermissions(): Promise<{ location: 'granted' | 'denied' | 'prompt' | 'limited' }>;
  requestPermissions(): Promise<{ location: 'granted' | 'denied' | 'prompt' | 'limited' }>;
}

/** 精度分级吸附网格，与后端 LocationPrivacy.Obscure 逐字对齐；Exact 只保留 6 位小数。 */
export function obscureCoordinates(
  latitude: number,
  longitude: number,
  precision: LocationPrecision,
): { latitude: number; longitude: number } {
  const lat = Math.min(90, Math.max(-90, latitude));
  const lon = longitude > 180 ? longitude - 360 : longitude < -180 ? longitude + 360 : longitude;
  const step = precision === 'Exact' ? 0 : precision === 'City' ? 0.1 : 1;
  if (step === 0) return { latitude: +lat.toFixed(6), longitude: +lon.toFixed(6) };
  const snap = (v: number) => +(Math.floor(v / step) * step + step / 2).toFixed(6);
  return { latitude: snap(lat), longitude: snap(lon) };
}

export function haversineKm(lat1: number, lon1: number, lat2: number, lon2: number): number {
  const rad = (d: number) => (d * Math.PI) / 180;
  const dLat = rad(lat2 - lat1);
  const dLon = rad(lon2 - lon1);
  const a = Math.sin(dLat / 2) ** 2 + Math.cos(rad(lat1)) * Math.cos(rad(lat2)) * Math.sin(dLon / 2) ** 2;
  return 2 * 6371.0088 * Math.asin(Math.min(1, Math.sqrt(a)));
}

/** 获取当前坐标：原生优先，浏览器兜底；权限被拒返回明确错误，由 UI 引导。 */
export async function getCurrentPosition(highAccuracy = false): Promise<CoarsePosition> {
  const plugin = await resolvePlugin<GeolocationPlugin>('Geolocation', '@capacitor/geolocation');
  if (plugin) {
    const perm = await plugin.checkPermissions();
    if (perm.location !== 'granted') {
      const next = await plugin.requestPermissions();
      if (next.location !== 'granted' && next.location !== 'limited')
        throw new Error('定位权限被拒绝，可在系统设置里重新开启');
    }
    const pos = await plugin.getCurrentPosition({
      enableHighAccuracy: highAccuracy,
      timeout: 10000,
      maximumAge: 30000,
    });
    return {
      latitude: pos.coords.latitude,
      longitude: pos.coords.longitude,
      accuracyM: pos.coords.accuracy ?? 0,
      timestamp: pos.timestamp,
    };
  }
  if (typeof navigator === 'undefined' || !navigator.geolocation)
    throw new Error('当前环境不支持定位');
  return new Promise((resolve, reject) => {
    navigator.geolocation.getCurrentPosition(
      (p) => resolve({
        latitude: p.coords.latitude,
        longitude: p.coords.longitude,
        accuracyM: p.coords.accuracy,
        timestamp: p.timestamp,
      }),
      (err) => reject(new Error(err.code === 1 ? '定位权限被拒绝，可在浏览器设置里重新开启' : '定位失败，请稍后再试')),
      { enableHighAccuracy: highAccuracy, timeout: 10000, maximumAge: 30000 },
    );
  });
}

/** 精度提示文案：让用户明白自己交出去的是什么，而不是默认勾选「精确」。 */
export const PRECISION_LABEL: Record<LocationPrecision, string> = {
  Exact: '精确（街道级）',
  City: '城市级（约 11km）',
  Coarse: '粗略（约 111km）',
};
