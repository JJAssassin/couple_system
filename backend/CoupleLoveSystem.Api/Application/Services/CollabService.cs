using System.Text.Json;
using CoupleLoveSystem.Core.Dtos;
using CoupleLoveSystem.Core.Enums;
using CoupleLoveSystem.Domain.Entities;
using CoupleLoveSystem.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CoupleLoveSystem.Application.Services;

/// <summary>
/// 阶段二 3.2 实时协作：基于 UpdateTime 的乐观锁 + 字段级写入。
///
/// 刻意不做 OT/CRDT 全量协同编辑：本项目的实体是「记录型」而非「文档型」，
/// 双方同时改同一字段是真冲突，必须让人裁决；字段级合并只用于互不重叠的字段。
/// 情侣隔离与 PermissionType=2 在这里显式再判一次——向量库/缓存之外，通用入口同样容易漏权限。
/// </summary>
public enum CollabStatus { Ok, NotFound, Conflict, Forbidden }

public sealed record CollabResult(CollabStatus Status, CollabSnapshotDto? Snapshot);

public class CollabService
{
    private readonly CoupleDbContext _db;

    public CollabService(CoupleDbContext db) => _db = db;

    private static readonly Dictionary<string, (Type Type, string[] Writable)> Modules =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["diary"] = (typeof(CoupleDiary), new[]
            {
                "Title", "Content", "MoodTag", "MoodScore", "PermissionType", "Weather", "DiaryDate"
            }),
            ["wish"] = (typeof(CoupleWish), new[]
            {
                "Title", "Description", "ExpectTime", "Priority", "Status", "ClaimUserId", "SortOrder"
            }),
            ["todo"] = (typeof(CoupleTodo), new[]
            {
                "Title", "Description", "IsDone", "DoneTime", "Priority", "DueTime", "Category", "AssigneeUserId", "SortOrder"
            }),
            ["board"] = (typeof(CoupleBoardMessage), new[]
            {
                "Content", "Color", "Pinned", "ImageUrl", "ReceiverUserId", "IsPrivate", "ScheduledAt"
            }),
        };

    public static bool IsSupported(string? module) =>
        !string.IsNullOrWhiteSpace(module) && Modules.ContainsKey(module);

    public async Task<CollabSnapshotDto?> GetAsync(string module, long id, long currentUserId, CancellationToken ct = default)
    {
        if (!Modules.TryGetValue(module, out var def)) return null;
        var entity = await FindVisibleAsync(def.Type, id, currentUserId, ct);
        if (entity is null) return null;
        return Snapshot(entity, def.Writable);
    }

    public async Task<CollabResult> UpdateAsync(
        string module,
        long id,
        string expectedVersion,
        IReadOnlyDictionary<string, JsonElement> fields,
        long currentUserId,
        CancellationToken ct = default)
    {
        if (!Modules.TryGetValue(module, out var def)) return new CollabResult(CollabStatus.NotFound, null);
        var entity = await FindVisibleAsync(def.Type, id, currentUserId, ct);
        if (entity is null) return new CollabResult(CollabStatus.NotFound, null);

        if (entity is IProtectable protectable)
        {
            // PrivateSelf 对方连读都不允许；ViewOnlyOther 可读不可写。
            if (protectable.PermissionType == PermissionType.PrivateSelf && protectable.CreateUserId != currentUserId)
                return new CollabResult(CollabStatus.Forbidden, null);
            if (protectable.PermissionType == PermissionType.ViewOnlyOther && protectable.CreateUserId != currentUserId)
                return new CollabResult(CollabStatus.Forbidden, Snapshot(entity, def.Writable));
        }

        var currentVersion = VersionOf(entity);
        var snapshot = Snapshot(entity, def.Writable);
        if (!string.Equals(expectedVersion, currentVersion, StringComparison.Ordinal))
            return new CollabResult(CollabStatus.Conflict, snapshot);

        var entry = _db.Entry(entity);
        var allowed = new HashSet<string>(def.Writable, StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in fields)
        {
            // 前端发 camelCase（title），EF 模型属性是 PascalCase（Title）；按白名单做不区分大小写映射。
            var propName = def.Writable.FirstOrDefault(p => string.Equals(p, key, StringComparison.OrdinalIgnoreCase));
            if (propName is null) continue;
            var prop = entry.Property(propName);
            var converted = JsonSerializer.Deserialize(value.GetRawText(), prop.Metadata.ClrType);
            prop.CurrentValue = converted;
        }

        if (entity is BaseEntity baseEntity)
        {
            baseEntity.UpdateUserId = currentUserId;
            baseEntity.UpdateTime = DateTime.UtcNow;
        }
        await _db.SaveChangesAsync(ct);
        return new CollabResult(CollabStatus.Ok, Snapshot(entity, def.Writable));
    }

    private async Task<BaseEntity?> FindVisibleAsync(Type type, long id, long currentUserId, CancellationToken ct)
    {
        var entity = await _db.FindAsync(type, new object[] { id }, ct) as BaseEntity;
        if (entity is null || entity.IsDeleted) return null;

        // FindAsync 不走全局查询过滤器，必须显式校验情侣空间，避免跨情侣改数据。
        var cid = CoupleContext.Current;
        if (!string.IsNullOrEmpty(cid) && !string.Equals(entity.CoupleId, cid, StringComparison.Ordinal))
            return null;

        return entity;
    }

    private static string VersionOf(BaseEntity entity)
        => (entity.UpdateTime ?? entity.CreateTime).ToString("O");

    private static CollabSnapshotDto Snapshot(BaseEntity entity, string[] writable)
    {
        var fields = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        var props = entity.GetType().GetProperties();
        foreach (var name in writable)
        {
            var prop = props.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            if (prop is null || !prop.CanRead) continue;
            fields[char.ToLowerInvariant(name[0]) + name[1..]] = prop.GetValue(entity);
        }
        return new CollabSnapshotDto { Version = VersionOf(entity), Fields = fields };
    }
}
