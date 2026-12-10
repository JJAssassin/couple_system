/** 阶段一 2.4 离线优先：核心实体与写队列的共享类型。 */

export type OfflineEntity = 'diary' | 'wish' | 'todo' | 'board';

export type OfflineAction =
  | 'create'
  | 'update'
  | 'delete'
  | 'toggle'
  | 'claim'
  | 'complete'
  | 'reorder'
  | 'pin'
  | 'reaction'
  | 'comment';

export type OfflineHttpMethod = 'POST' | 'PUT' | 'DELETE';

/** 一条待重放的离线写操作。 */
export interface OfflineOp {
  /** 队列内唯一 ID，同时用于稳定的排序与删除。 */
  id: string;
  /** 用户/情侣隔离键。绝不允许跨 scope 重放或读取。 */
  scope: string;
  entity: OfflineEntity;
  action: OfflineAction;
  method: OfflineHttpMethod;
  /** 相对 URL，例如 /diary/create。 */
  url: string;
  params?: Record<string, unknown>;
  body?: unknown;
  /** 与后端幂等中间件约定：同一 key 只会被执行一次。 */
  idempotencyKey: string;
  /** create 时前端生成的负数临时 id，用于乐观 UI 与重放后的替换。 */
  tempId?: number;
  /** 被修改的实体 id（update/delete/toggle 等）。 */
  entityId?: number;
  /** 离线写开始时的服务端快照；重放遇 409 时用于字段级三方合并。 */
  baseSnapshot?: Record<string, unknown>;
  createdAt: string;
  attempts: number;
  status: 'pending' | 'failed';
  lastError?: string;
}

/** 传给 enqueueOfflineOp 的输入，系统字段由队列补齐。 */
export type OfflineOpInput = Omit<
  OfflineOp,
  'id' | 'scope' | 'createdAt' | 'attempts' | 'status' | 'lastError'
> & {
  id?: string;
  scope?: string;
  createdAt?: string;
};

/** IndexedDB 镜像中的实体记录。 */
export interface CachedEntityRecord<T extends Record<string, unknown> = Record<string, unknown>> {
  key: string;
  scope: string;
  entity: OfflineEntity;
  entityId: number;
  data: T;
  updatedAt: string;
}

/** API 模块生成离线操作所需的描述。 */
export interface OfflineWriteSpec<T> {
  entity: OfflineEntity;
  action: OfflineAction;
  method: OfflineHttpMethod;
  url: string;
  params?: Record<string, unknown>;
  body?: unknown;
  entityId?: number;
  /** 修改前看到的服务端快照，供重放冲突时做字段级合并。 */
  baseSnapshot?: Record<string, unknown>;
  /** 离线时直接返回给视图的乐观 DTO / 结果，保证交互不中断。 */
  optimistic: T;
}

/** 离线同步完成后广播给视图的事件载荷。 */
export interface OfflineSyncedDetail {
  entity: OfflineEntity;
  action: OfflineAction;
  tempId?: number;
  entityId?: number;
  /** 服务端返回的真实数据（若响应体可解析）。 */
  result?: unknown;
}
