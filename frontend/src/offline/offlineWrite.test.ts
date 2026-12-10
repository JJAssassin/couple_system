import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { __resetOfflineMemoryForTests } from './idb';
import { withOfflineWrite } from './offlineWrite';
import { listOfflineOps, offlinePendingCount, refreshOfflineState } from './queue';

function setOnline(value: boolean) {
  Object.defineProperty(navigator, 'onLine', { configurable: true, value });
}

function spec() {
  return {
    entity: 'diary' as const,
    action: 'create' as const,
    method: 'POST' as const,
    url: '/diary/create',
    body: { title: '离线日记' },
    optimistic: { id: -123, title: '离线日记' },
  };
}

describe('withOfflineWrite', () => {
  beforeEach(() => {
    __resetOfflineMemoryForTests();
    localStorage.clear();
    localStorage.setItem('cl_profile', JSON.stringify({ id: 7, roleType: 1 }));
    setOnline(true);
  });

  afterEach(() => setOnline(true));

  it('浏览器离线时不打后端，直接入队并返回乐观值', async () => {
    setOnline(false);
    const online = vi.fn();

    const result = await withOfflineWrite(online, spec);

    expect(online).not.toHaveBeenCalled();
    expect(result).toEqual({ id: -123, title: '离线日记' });
    expect(offlinePendingCount.value).toBe(1);
    const ops = await listOfflineOps('u:7');
    expect(ops).toHaveLength(1);
    expect(ops[0].idempotencyKey).toContain('u:7|diary|create');
  });

  it('在线但网络层失败时入队', async () => {
    const networkError = Object.assign(new Error('Network Error'), { response: undefined });
    await expect(
      withOfflineWrite(() => Promise.reject(networkError), spec),
    ).resolves.toEqual({ id: -123, title: '离线日记' });
    expect(offlinePendingCount.value).toBe(1);
    expect(await listOfflineOps('u:7')).toHaveLength(1);
  });

  it('业务失败不写队列，原错误照常抛出', async () => {
    const businessError = Object.assign(new Error('参数错误'), { response: { status: 400 } });
    await expect(
      withOfflineWrite(() => Promise.reject(businessError), spec),
    ).rejects.toThrow('参数错误');
    expect(await listOfflineOps('u:7')).toHaveLength(0);
    await refreshOfflineState('u:7');
    expect(offlinePendingCount.value).toBe(0);
  });
});
