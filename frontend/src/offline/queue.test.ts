import { beforeEach, describe, expect, it } from 'vitest';
import { __resetOfflineMemoryForTests } from './idb';
import {
  cacheEntities,
  clearOfflineScope,
  enqueueOfflineOp,
  getCachedEntities,
  listOfflineOps,
  markOfflineOpFailed,
  offlineFailedCount,
  offlinePendingCount,
  removeOfflineOp,
} from './queue';

function setProfile(id: number) {
  localStorage.setItem('cl_profile', JSON.stringify({ id, nickName: `u${id}`, roleType: 1 }));
}

function opInput(overrides: Record<string, unknown> = {}) {
  return {
    entity: 'diary' as const,
    action: 'create' as const,
    method: 'POST' as const,
    url: '/diary/create',
    body: { title: '离线日记', content: '内容', moodScore: 5, permissionType: 1 },
    idempotencyKey: 'idem-test',
    scope: 'u:1',
    ...overrides,
  };
}

describe('离线写队列', () => {
  beforeEach(() => {
    __resetOfflineMemoryForTests();
    localStorage.clear();
    setProfile(1);
  });

  it('入队后按 scope 隔离并按创建时间排序', async () => {
    await enqueueOfflineOp(opInput({ createdAt: '2026-12-08T10:00:00.000Z', idempotencyKey: 'a' }));
    await enqueueOfflineOp(opInput({
      createdAt: '2026-12-08T09:00:00.000Z',
      idempotencyKey: 'b',
      scope: 'u:2',
    }));
    await enqueueOfflineOp(opInput({ createdAt: '2026-12-08T11:00:00.000Z', idempotencyKey: 'c' }));

    const ops = await listOfflineOps('u:1');
    expect(ops.map((op) => op.idempotencyKey)).toEqual(['a', 'c']);
    expect(offlinePendingCount.value).toBe(2);
  });

  it('失败项与待重放项分开计数，删除后同步刷新', async () => {
    const op = await enqueueOfflineOp(opInput());
    await markOfflineOpFailed(op.id, '服务端拒绝：标题不能为空');
    expect(offlinePendingCount.value).toBe(0);
    expect(offlineFailedCount.value).toBe(1);

    await removeOfflineOp(op.id);
    expect(offlineFailedCount.value).toBe(0);
    expect(await listOfflineOps('u:1')).toEqual([]);
  });

  it('实体镜像按 scope 隔离，clearOfflineScope 只清当前账号', async () => {
    await cacheEntities('diary', [{ id: 1, title: 'A' }], 'u:1');
    await cacheEntities('diary', [{ id: 2, title: 'B' }], 'u:2');
    await enqueueOfflineOp(opInput({ scope: 'u:1' }));
    await enqueueOfflineOp(opInput({ scope: 'u:2', idempotencyKey: 'other' }));

    await clearOfflineScope('u:1');

    expect(await getCachedEntities('diary', 'u:1')).toEqual([]);
    expect(await getCachedEntities('diary', 'u:2')).toEqual([{ id: 2, title: 'B' }]);
    expect(await listOfflineOps('u:1')).toEqual([]);
    expect((await listOfflineOps('u:2')).map((op) => op.idempotencyKey)).toEqual(['other']);
  });
});
