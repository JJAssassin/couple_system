import { getCollabSnapshot, isCollabConflict, updateCollabFields, type CollabSnapshot } from '@/api/collab';
import { mergeOfflineEntity } from '@/offline/merge';

export interface CollabSaveResult<T extends Record<string, unknown>> {
  snapshot: CollabSnapshot;
  /** 双方都改了同一字段时非空；调用方必须提示人工裁决，不能静默覆盖。 */
  conflicts: string[];
  local: T;
}

/**
 * 阶段二 3.2：字段级协作保存。
 * 先按本地拿到的版本写入；若服务端返回 409，则做三方合并后用新版本重试一次。
 * 合并只处理互不重叠的字段；真冲突保留清单交给 UI / 用户裁决。
 */
export async function saveWithConflictMerge<T extends Record<string, unknown>>(
  module: string,
  id: number,
  base: T | undefined,
  local: T,
  version: string,
): Promise<CollabSaveResult<T>> {
  const fields = Object.fromEntries(Object.entries(local).filter(([key]) => !key.endsWith('Time') && key !== 'version'));
  try {
    const snapshot = await updateCollabFields(module, id, version, fields);
    return { snapshot, conflicts: [], local };
  } catch (err) {
    if (!isCollabConflict(err)) throw err;
    const remote = err.response.data.data as CollabSnapshot;
    const merged = mergeOfflineEntity(
      base as Record<string, unknown> | undefined,
      local as Record<string, unknown>,
      remote.fields,
    );
    const nextVersion = remote.version;
    const snapshot = await updateCollabFields(module, id, nextVersion, merged.value);
    return { snapshot, conflicts: merged.conflicts, local: merged.value as T };
  }
}

export async function loadCollab(module: string, id: number) {
  return getCollabSnapshot(module, id);
}
