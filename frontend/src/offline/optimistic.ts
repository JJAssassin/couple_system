import { currentUserId } from './queue';
import type { OfflineAction, OfflineEntity } from './types';

type Loose = Record<string, unknown>;

/** 负数临时 id：不与服务端自增 id 冲突，且视图的乐观排序/替换可直接用。 */
export function nextTempId(): number {
  return -(Date.now() + Math.floor(Math.random() * 1000));
}

function now(): string {
  return new Date().toISOString();
}

/**
 * 生成离线写操作返回给视图的乐观 DTO。
 * 只保证「字段齐全、视图可渲染」，真实值由联网重放后的服务端响应覆盖。
 */
export function buildOptimisticEntity(
  entity: OfflineEntity,
  action: OfflineAction,
  body: unknown,
  opts: { id?: number; existing?: Loose } = {},
): unknown {
  const payload = (body && typeof body === 'object' ? body : {}) as Loose;
  const base = opts.existing ?? {};
  const userId = currentUserId();
  const stamp = now();
  const id = opts.id ?? (payload.id as number | undefined) ?? nextTempId();

  if (action === 'delete') return { id, success: true };
  if (action === 'reorder') return { ids: payload.ids ?? [], success: true };

  switch (entity) {
    case 'diary':
      return {
        ...base,
        ...payload,
        id,
        moodScore: payload.moodScore ?? base.moodScore ?? 0,
        permissionType: payload.permissionType ?? base.permissionType ?? 1,
        title: payload.title ?? base.title ?? '',
        content: payload.content ?? base.content ?? '',
        createUserId: base.createUserId ?? userId,
        createTime: base.createTime ?? stamp,
      };
    case 'wish': {
      const status = action === 'complete' ? 2 : (payload.status ?? base.status ?? 0);
      return {
        ...base,
        ...payload,
        id,
        status,
        wishType: payload.wishType ?? base.wishType ?? 1,
        priority: payload.priority ?? base.priority ?? 0,
        title: payload.title ?? base.title ?? '',
        claimUserId: action === 'claim' ? userId : (base.claimUserId ?? payload.claimUserId),
        completeTime: action === 'complete' ? stamp : (base.completeTime ?? payload.completeTime),
        createUserId: base.createUserId ?? userId,
        createTime: base.createTime ?? stamp,
      };
    }
    case 'todo': {
      const isDone = action === 'toggle' ? !base.isDone : (payload.isDone ?? base.isDone ?? false);
      return {
        ...base,
        ...payload,
        id,
        isDone,
        title: payload.title ?? base.title ?? '',
        priority: payload.priority ?? base.priority ?? 0,
        doneTime: isDone ? stamp : null,
        doneUserId: isDone ? userId : null,
        assigneeUserId: payload.assigneeUserId ?? base.assigneeUserId ?? null,
        createUserId: base.createUserId ?? userId,
        createTime: base.createTime ?? stamp,
      };
    }
    case 'board':
      return {
        ...base,
        ...payload,
        id,
        pinned: action === 'pin' ? !base.pinned : (payload.pinned ?? base.pinned ?? false),
        isPrivate: payload.isPrivate ?? base.isPrivate ?? false,
        isUnlocked: base.isUnlocked ?? true,
        reactions: base.reactions ?? {},
        content: payload.content ?? base.content ?? '',
        createUserId: base.createUserId ?? userId,
        createTime: base.createTime ?? stamp,
      };
  }
}
