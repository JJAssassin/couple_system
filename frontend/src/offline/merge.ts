/**
 * 阶段一 2.4 · 遗留 4.3「字段级合并」。
 *
 * 三方合并：base 是离线写开始时看到的旧快照，local 是本地乐观值，remote 是服务端当前值。
 * 规则（按 UpdateTime 决定最后写入者，且只合并真正被一方修改的字段）：
 * - local === base → 取 remote（本地没改，服务端改了）
 * - remote === base → 取 local（服务端没改，本地改了）
 * - local === remote → 任取其一（双方一致）
 * - 双方都改且不同 → 记为冲突字段；按较新的时间戳取值，但保留冲突清单供 UI 提示人工裁决
 */
export interface MergeResult<T extends Record<string, unknown>> {
  value: T;
  conflicts: string[];
}

type Loose = Record<string, unknown>;

function changed(a: unknown, b: unknown): boolean {
  return JSON.stringify(a) !== JSON.stringify(b);
}

function timestampOf(value: Loose): number {
  const raw = value.UpdateTime ?? value.updateTime ?? value.UpdatedAt ?? value.updatedAt ?? value.CreateTime ?? value.createTime;
  if (typeof raw !== 'string' && typeof raw !== 'number') return 0;
  const t = typeof raw === 'number' ? raw : Date.parse(raw);
  return Number.isFinite(t) ? t : 0;
}

export function mergeOfflineEntity<T extends Loose>(
  base: T | undefined,
  local: T,
  remote: T,
): MergeResult<T> {
  const old = (base ?? {}) as Loose;
  const mine = local as Loose;
  const theirs = remote as Loose;
  const merged: Loose = { ...theirs };
  const conflicts: string[] = [];

  const keys = new Set([...Object.keys(old), ...Object.keys(mine), ...Object.keys(theirs)]);
  for (const key of keys) {
    const o = old[key];
    const l = mine[key];
    const r = theirs[key];
    if (changed(l, r)) {
      if (!changed(l, o)) {
        merged[key] = r;
      } else if (!changed(r, o)) {
        merged[key] = l;
      } else {
        conflicts.push(key);
        // 时间戳只用于给出可用值；冲突清单仍保留，UI 必须明确提示人工裁决。
        merged[key] = timestampOf(mine) >= timestampOf(theirs) ? l : r;
      }
    }
  }

  return { value: merged as T, conflicts };
}
