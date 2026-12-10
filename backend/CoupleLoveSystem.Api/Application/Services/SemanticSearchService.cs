using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using CoupleLoveSystem.Core.Dtos;
using CoupleLoveSystem.Core.Enums;
using CoupleLoveSystem.Domain.Entities;
using CoupleLoveSystem.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CoupleLoveSystem.Application.Services;

/// <summary>
/// 阶段三 4.4 语义搜索。
///
/// 无外部 Embedding 凭据时使用确定性的字符 bigram 向量（本地可跑、无隐私外发），
/// 接了 Provider 后可在同一接口替换为真实 embedding；检索语义不变。
///
/// 安全红线：向量库/内存索引不像 EF 那样自动带全局查询过滤器，因此这里显式做
/// CoupleId + PermissionType + IsDeleted 三重过滤，并为越权场景写了专门测试。
/// </summary>
public class SemanticSearchService
{
    private readonly CoupleDbContext _db;

    // 按情侣空间 + 用户分键的轻量增量索引：文档数量变化时重建，否则复用。
    private static readonly ConcurrentDictionary<string, (int Count, List<SearchDoc> Docs)> Index = new();

    public SemanticSearchService(CoupleDbContext db) => _db = db;

    public async Task<List<SearchHitDto>> SearchAsync(string query, long currentUserId, string? coupleId, int top = 8, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(query) || string.IsNullOrWhiteSpace(coupleId)) return new List<SearchHitDto>();
        top = Math.Clamp(top, 1, 20);
        var docs = await GetIndexAsync(currentUserId, coupleId, ct);
        var qVector = Vectorize(query);
        if (qVector.Count == 0) return new List<SearchHitDto>();

        return docs
            .Select(doc => new { Doc = doc, Score = Cosine(qVector, doc.Vector) + KeywordBoost(query, doc.Text) })
            .Where(x => x.Score > 0.01)
            .OrderByDescending(x => x.Score)
            .Take(top)
            .Select(x => new SearchHitDto
            {
                Id = x.Doc.Id,
                Module = x.Doc.Module,
                Title = x.Doc.Title,
                Snippet = Snippet(x.Doc.Text, query),
                Score = Math.Round(x.Score, 4),
                OccurredAt = x.Doc.OccurredAt
            })
            .ToList();
    }

    private async Task<List<SearchDoc>> GetIndexAsync(long currentUserId, string coupleId, CancellationToken ct)
    {
        var diaries = await _db.Diaries
            .Where(d => !d.IsDeleted && d.CoupleId == coupleId)
            .Where(d => d.PermissionType != PermissionType.PrivateSelf || d.CreateUserId == currentUserId)
            .Select(d => new { d.Id, d.Title, d.Content, d.CreateTime, d.DiaryDate })
            .ToListAsync(ct);
        var wishes = await _db.Wishes
            .Where(w => !w.IsDeleted && w.CoupleId == coupleId)
            .Select(w => new { w.Id, w.Title, w.Description, w.CreateTime })
            .ToListAsync(ct);
        var boards = await _db.BoardMessages
            .Where(b => !b.IsDeleted && b.CoupleId == coupleId && !b.IsPrivate)
            .Select(b => new { b.Id, Content = b.Content, b.CreateTime })
            .ToListAsync(ct);
        var places = await _db.PlaceVisits
            .Where(p => !p.IsDeleted && p.CoupleId == coupleId)
            .Select(p => new { p.Id, p.Title, p.Note, p.City, p.VisitedAt })
            .ToListAsync(ct);

        var docs = new List<SearchDoc>();
        docs.AddRange(diaries.Select(d => new SearchDoc(d.Id, "diary", d.Title,
            $"{d.Title} {StripHtml(d.Content)}", d.DiaryDate ?? d.CreateTime)));
        docs.AddRange(wishes.Select(w => new SearchDoc(w.Id, "wish", w.Title,
            $"{w.Title} {w.Description}", w.CreateTime)));
        docs.AddRange(boards.Select(b => new SearchDoc(b.Id, "board", "留言",
            b.Content, b.CreateTime)));
        docs.AddRange(places.Select(p => new SearchDoc(p.Id, "placevisit", p.Title,
            $"{p.Title} {p.City} {p.Note}", p.VisitedAt)));

        foreach (var d in docs) d.Vector = Vectorize(d.Text);

        // 数量变化即重建；标题/正文修改而数量不变时，下一次写入会由调用方显式 Invalidate。
        var key = $"{coupleId}|{currentUserId}";
        var count = docs.Count;
        if (Index.TryGetValue(key, out var cached) && cached.Count == count) return cached.Docs;
        Index[key] = (count, docs);
        return docs;
    }

    public static void Invalidate(string coupleId, long currentUserId)
        => Index.TryRemove($"{coupleId}|{currentUserId}", out _);

    private static Dictionary<string, double> Vectorize(string text)
    {
        var normalized = StripHtml(text).ToLowerInvariant();
        var tokens = Regex.Matches(normalized, @"[\u4e00-\u9fa5]{2,}|[a-z0-9]{2,}")
            .Select(m => m.Value)
            .ToList();
        // 中文按 bigram 切分，让「第一次看海」与「第一次看海的地方」有共享向量维度。
        var grams = new List<string>();
        foreach (var t in tokens)
        {
            grams.Add(t);
            if (t.Length == 1) continue;
            if (t.All(c => c >= '\u4e00' && c <= '\u9fa9'))
                for (var i = 0; i < t.Length - 1; i++) grams.Add(t.Substring(i, 2));
        }
        var vec = new Dictionary<string, double>();
        foreach (var g in grams) vec[g] = vec.TryGetValue(g, out var n) ? n + 1 : 1;
        var norm = Math.Sqrt(vec.Values.Sum(v => v * v));
        if (norm > 0)
            foreach (var k in vec.Keys.ToList()) vec[k] /= norm;
        return vec;
    }

    private static double Cosine(Dictionary<string, double> a, Dictionary<string, double> b)
    {
        var sum = 0d;
        foreach (var (k, v) in a)
            if (b.TryGetValue(k, out var bv)) sum += v * bv;
        return sum;
    }

    private static double KeywordBoost(string query, string text)
    {
        var q = query.Trim().ToLowerInvariant();
        return string.IsNullOrEmpty(q) ? 0 : (text.Contains(q, StringComparison.OrdinalIgnoreCase) ? 0.35 : 0);
    }

    private static string StripHtml(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return string.Empty;
        return Regex.Replace(html, "<[^>]+>", " ").Replace("&nbsp;", " ");
    }

    private static string Snippet(string text, string query)
    {
        var flat = StripHtml(text);
        var idx = flat.IndexOf(query, StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return flat.Length <= 120 ? flat : flat[..120] + "…";
        var start = Math.Max(0, idx - 30);
        var end = Math.Min(flat.Length, start + 120);
        return (start > 0 ? "…" : "") + flat[start..end] + (end < flat.Length ? "…" : "");
    }

    private sealed class SearchDoc
    {
        public SearchDoc(long id, string module, string title, string text, DateTime occurredAt)
        {
            Id = id; Module = module; Title = title; Text = text; OccurredAt = occurredAt;
        }
        public long Id { get; }
        public string Module { get; }
        public string Title { get; }
        public string Text { get; }
        public DateTime OccurredAt { get; }
        public Dictionary<string, double> Vector { get; set; } = new();
    }
}
