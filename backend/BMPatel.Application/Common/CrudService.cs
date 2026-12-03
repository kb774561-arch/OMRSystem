using System.Linq.Expressions;
using System.Reflection;
using BMPatel.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace BMPatel.Application.Common;

public interface IRow { Guid Id { get; } uint Version { get; } }
public abstract class InputBase { public uint? Version { get; set; } }

/// <summary>Excel header for a list column. Columns without this attribute are not exported.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class ColAttribute(string header) : Attribute { public string Header { get; } = header; }

/// <summary>Shared list, view, create, edit, delete and export logic for master data.</summary>
public abstract class CrudService<TEntity, TRow, TInput>(IAppDbContext db, IExcelService excel)
    where TEntity : AuditableEntity, new() where TRow : class, IRow where TInput : InputBase
{
    protected IAppDbContext Db { get; } = db;
    protected IExcelService Excel { get; } = excel;

    protected abstract Expression<Func<TEntity, TRow>> Projection { get; }
    protected abstract string[] SearchFields { get; }
    protected abstract string DefaultSort { get; }
    protected virtual string EntityLabel => typeof(TEntity).Name;
    protected virtual IQueryable<TEntity> Scope() => Db.Set<TEntity>().AsNoTracking();
    protected virtual IQueryable<TEntity> ForEdit() => Db.Set<TEntity>();
    protected abstract Task ApplyAsync(TEntity e, TInput i, bool isNew, CancellationToken ct);
    protected virtual Task BeforeDeleteAsync(TEntity e, CancellationToken ct) => Task.CompletedTask;
    protected virtual Task AfterSaveAsync(TEntity e, TInput i, bool isNew, CancellationToken ct) => Task.CompletedTask;

    protected IQueryable<TRow> Rows() => Scope().Select(Projection);

    public virtual Task<PagedResult<TRow>> ListAsync(PageRequest r, CancellationToken ct = default) => Rows().PageAsync(r, SearchFields, DefaultSort, ct);

    public virtual async Task<TRow> GetAsync(Guid id, CancellationToken ct = default) =>
        await Scope().Where(e => e.Id == id).Select(Projection).FirstOrDefaultAsync(ct) ?? throw new NotFoundException(EntityLabel);

    public virtual async Task<TRow> CreateAsync(TInput i, CancellationToken ct = default)
    {
        var e = new TEntity();
        await ApplyAsync(e, i, true, ct);
        Db.Set<TEntity>().Add(e);
        await Db.SaveChangesAsync(ct);
        await AfterSaveAsync(e, i, true, ct);
        return await GetAsync(e.Id, ct);
    }

    public virtual async Task<TRow> UpdateAsync(Guid id, TInput i, CancellationToken ct = default)
    {
        var e = await ForEdit().GetAsync(id, ct);
        Db.CheckVersion(e, i.Version);
        await ApplyAsync(e, i, false, ct);
        await Db.SaveChangesAsync(ct);
        await AfterSaveAsync(e, i, false, ct);
        return await GetAsync(id, ct);
    }

    public virtual async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var e = await ForEdit().GetAsync(id, ct);
        await BeforeDeleteAsync(e, ct);
        e.IsDeleted = true;
        await Db.SaveChangesAsync(ct);
    }

    public virtual async Task<byte[]> ExportAsync(PageRequest r, CancellationToken ct = default) =>
        ExcelRows.Export(Excel, EntityLabel, await Rows().AllAsync(r, SearchFields, DefaultSort, ct));

    protected async Task UniqueAsync(Expression<Func<TEntity, bool>> clash, string field, string message, CancellationToken ct)
    {
        if (await Db.Set<TEntity>().AnyAsync(clash, ct)) throw new FieldErrorException(field, message);
    }
    protected async Task NotUsedAsync<TOther>(Expression<Func<TOther, bool>> uses, string what, CancellationToken ct) where TOther : class
    {
        if (await Db.Set<TOther>().AnyAsync(uses, ct)) throw new BusinessException($"This record is used by {what}, so it cannot be deleted. Make it inactive instead.");
    }
    protected async Task ExistsAsync<TOther>(Guid id, string field, string label, CancellationToken ct) where TOther : Entity
    {
        if (!await Db.Set<TOther>().AnyAsync(x => x.Id == id, ct)) throw new FieldErrorException(field, $"Select a valid {label}.");
    }
}

public static class ExcelRows
{
    public static byte[] Export<T>(IExcelService excel, string title, IEnumerable<T> rows)
    {
        var cols = typeof(T).GetProperties().Select(p => (p, a: p.GetCustomAttribute<ColAttribute>())).Where(x => x.a is not null).ToArray();
        return excel.Export(title, title, cols.Select(c => c.a!.Header).ToList(),
            rows.Select(r => (IReadOnlyList<object?>)cols.Select(c => c.p.GetValue(r)).ToList()));
    }
}
