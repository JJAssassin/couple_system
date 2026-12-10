import { beforeEach, describe, expect, it, vi } from 'vitest';

vi.mock('@/utils/native', () => ({
  resolvePlugin: vi.fn(async () => null), // 无原生插件：只测本地距离与去重逻辑
}));

import { useGeofence } from './useGeofence';

describe('地理围栏（默认关闭、本机存储、24h 去重）', () => {
  beforeEach(() => {
    localStorage.clear();
    vi.useRealTimers();
  });

  it('默认关闭且没有围栏', () => {
    const fence = useGeofence();
    expect(fence.enabled.value).toBe(false);
    expect(fence.fences.value).toEqual([]);
    fence.stop();
  });

  it('进入半径内触发一次，24 小时内不重复', () => {
    const fence = useGeofence();
    fence.addFence({ id: 'f1', name: '西湖', latitude: 30.25, longitude: 120.15, radiusM: 500 });

    const now = 1_800_000_000_000;
    fence.checkPosition(30.251, 120.151, now);
    expect(fence.fences.value[0].name).toBe('西湖');
    expect(JSON.parse(localStorage.getItem('cl_geofence_last') || '{}').f1).toBe(now);

    fence.checkPosition(30.251, 120.151, now + 60_000);
    expect(JSON.parse(localStorage.getItem('cl_geofence_last') || '{}').f1).toBe(now);

    fence.checkPosition(30.251, 120.151, now + 25 * 60 * 60 * 1000);
    expect(JSON.parse(localStorage.getItem('cl_geofence_last') || '{}').f1).toBe(now + 25 * 60 * 60 * 1000);
    fence.stop();
  });

  it('半径外不触发', () => {
    const fence = useGeofence();
    fence.addFence({ id: 'f2', name: '海边', latitude: 24.48, longitude: 118.08, radiusM: 300 });
    fence.checkPosition(30.25, 120.15, 1_800_000_000_000);
    expect(JSON.parse(localStorage.getItem('cl_geofence_last') || '{}').f2).toBeUndefined();
    fence.stop();
  });
});
