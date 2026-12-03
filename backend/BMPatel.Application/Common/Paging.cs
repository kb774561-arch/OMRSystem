using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;

namespace BMPatel.Application.Common;

public class PageRequest
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public string? Search { get; set; }
    /// <summary>Property name; a leading minus sorts descending.</summary>
    public string? Sort { get; set; }
    /// <summary>Column filters: name = value. Ranges use name_from and name_to. A comma list means "any of".</summary>
    public Dictionary<string, string> Filters { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

public static class PagingExtensions
{
    public const int MaxPageSize = 200, MaxExport = 20000;

    public static async Task<PagedResult<T>> PageAsync<T>(this IQueryable<T> q, PageRequest r, string[] searchFields, string defaultSort, CancellationToken ct = default)
    {
        q = q.Filtered(r, searchFields);
        var total = await q.CountAsync(ct);
        int size = Math.Clamp(r.PageSize, 1, MaxPageSize), page = Math.Max(1, r.Page);
        var items = await q.Sorted(r.Sort, defaultSort).Skip((page - 1) * size).Take(size).ToListAsync(ct);
        return new(items, total, page, size);
    }

    public static Task<List<T>> AllAsync<T>(this IQueryable<T> q, PageRequest r, string[] searchFields, string defaultSort, CancellationToken ct = default) =>
        q.Filtered(r, searchFields).Sorted(r.Sort, defaultSort).Take(MaxExport).ToListAsync(ct);

    public static IQueryable<T> Filtered<T>(this IQueryable<T> q, PageRequest r, string[] searchFields)
    {
        var p = Expression.Parameter(typeof(T), "x");
        if (!string.IsNullOrWhiteSpace(r.Search))
        {
            // Every word must appear in at least one of the search fields.
            foreach (var word in r.Search.Trim().ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(6))
            {
                Expression? any = null;
                foreach (var f in searchFields)
                {
                    var c = Contains(Expression.Property(p, f), word);
                    any = any is null ? c : Expression.OrElse(any, c);
                }
                if (any is not null) q = q.Where(Expression.Lambda<Func<T, bool>>(any, p));
            }
        }
        foreach (var (key, raw) in r.Filters)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            string name = key, op = "eq";
            if (key.EndsWith("_from", StringComparison.OrdinalIgnoreCase)) (name, op) = (key[..^5], "ge");
            else if (key.EndsWith("_to", StringComparison.OrdinalIgnoreCase)) (name, op) = (key[..^3], "le");
            var prop = Find<T>(name) ?? throw new FieldErrorException(key, $"'{name}' is not a column that can be filtered.");
            var body = Condition(Expression.Property(p, prop), prop.PropertyType, raw.Trim(), op, key);
            q = q.Where(Expression.Lambda<Func<T, bool>>(body, p));
        }
        return q;
    }

    public static IQueryable<T> Sorted<T>(this IQueryable<T> q, string? sort, string defaultSort)
    {
        IOrderedQueryable<T>? o = null;
        foreach (var part in (string.IsNullOrWhiteSpace(sort) ? defaultSort : sort).Csv().Take(3))
        {
            var desc = part.StartsWith('-');
            var prop = Find<T>(part.TrimStart('-'));
            if (prop is null) continue;
            var p = Expression.Parameter(typeof(T), "x");
            var key = Expression.Lambda(Expression.Property(p, prop), p);
            var method = o is null ? (desc ? "OrderByDescending" : "OrderBy") : (desc ? "ThenByDescending" : "ThenBy");
            var call = Expression.Call(typeof(Queryable), method, [typeof(T), prop.PropertyType], (o ?? q).Expression, Expression.Quote(key));
            o = (IOrderedQueryable<T>)q.Provider.CreateQuery<T>(call);
        }
        return o ?? q;
    }

    private static PropertyInfo? Find<T>(string name) => typeof(T).GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);

    private static Expression Contains(Expression prop, string lower)
    {
        var call = Expression.Call(Expression.Call(prop, nameof(string.ToLower), null), nameof(string.Contains), null, Expression.Constant(lower));
        return Expression.AndAlso(Expression.NotEqual(prop, Expression.Constant(null, typeof(string))), call);
    }

    private static Expression Condition(Expression prop, Type type, string raw, string op, string key)
    {
        if (type == typeof(string)) return Contains(prop, raw.ToLowerInvariant());
        var core = Nullable.GetUnderlyingType(type) ?? type;
        if (op == "eq" && raw.Contains(','))
        {
            Expression? any = null;
            foreach (var v in raw.Csv())
            {
                var c = Expression.Equal(prop, Const(core, type, v, key, false));
                any = any is null ? c : Expression.OrElse(any, c);
            }
            return any ?? Expression.Constant(true);
        }
        var val = Const(core, type, raw, key, op == "le");
        return op switch { "ge" => Expression.GreaterThanOrEqual(prop, val), "le" => Expression.LessThanOrEqual(prop, val), _ => Expression.Equal(prop, val) };
    }

    private static Expression Const(Type core, Type type, string raw, string key, bool endOfDay)
    {
        object v;
        try
        {
            v = core.IsEnum ? Enum.Parse(core, raw, true)
                : core == typeof(Guid) ? Guid.Parse(raw)
                : core == typeof(bool) ? bool.Parse(raw)
                : core == typeof(DateOnly) ? DateOnly.Parse(raw, CultureInfo.InvariantCulture)
                : core == typeof(DateTime) ? DateTime.SpecifyKind(DateTime.Parse(raw, CultureInfo.InvariantCulture), DateTimeKind.Utc).AddTicks(endOfDay && raw.Length == 10 ? TimeSpan.TicksPerDay - 10 : 0)
                : Convert.ChangeType(raw, core, CultureInfo.InvariantCulture);
        }
        catch (Exception e) when (e is FormatException or ArgumentException or OverflowException or InvalidCastException)
        {
            throw new FieldErrorException(key, $"'{raw}' is not a valid value.");
        }
        return Expression.Convert(Expression.Constant(v, core), type);
    }
}
