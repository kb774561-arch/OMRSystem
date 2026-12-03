using BMPatel.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace BMPatel.Application.Common;

public class NotFoundException(string what) : Exception($"{what} was not found.");
public class ForbiddenException(string message = "You do not have permission to do this.") : Exception(message);
/// <summary>The request is valid but breaks a business rule (HTTP 409).</summary>
public class BusinessException(string message) : Exception(message);
public class FieldErrorException(Dictionary<string, string[]> errors) : Exception("Please correct the highlighted fields.")
{
    public FieldErrorException(string field, string message) : this(new Dictionary<string, string[]> { [field] = [message] }) { }
    public Dictionary<string, string[]> Errors { get; } = errors;
}

public interface ICurrentUser
{
    Guid? UserId { get; }
    string UserName { get; }
    string FullName { get; }
    string RoleCode { get; }
    Guid? TeacherId { get; }
    Guid? StudentId { get; }
    string? Ip { get; }
    bool Has(string permission);
}

public interface IAppDbContext
{
    DbSet<T> Set<T>() where T : class;
    DatabaseFacade Database { get; }
    ChangeTracker ChangeTracker { get; }
    EntityEntry<T> Entry<T>(T entity) where T : class;
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

public interface IFileStorage
{
    Task<string> SaveAsync(string area, string fileName, Stream content, CancellationToken ct = default);
    Task<string> SaveAsync(string area, string fileName, byte[] content, CancellationToken ct = default);
    Stream OpenRead(string path);
    Task<byte[]> ReadAsync(string path, CancellationToken ct = default);
    bool Exists(string? path);
}

public interface IExcelService
{
    byte[] Export(string sheetName, string title, IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<object?>> rows);
    /// <summary>Reads the first sheet. Row 1 holds headers; keys are lower-cased without spaces.</summary>
    List<(int RowNo, Dictionary<string, string> Cells)> Read(Stream stream);
    byte[] Template(string sheetName, IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<object?>> samples, string notes);
}

public interface IAuditService
{
    /// <summary>Adds an audit row to the current unit of work.</summary>
    void Log(string action, string entityType, object? entityId, string summary, object? details = null);
}

public interface INotifier
{
    Task NotifyPermissionAsync(string permission, string title, string message, string? link = null, CancellationToken ct = default);
    Task NotifyUserAsync(Guid userId, string title, string message, string? link = null, CancellationToken ct = default);
}

public record ImportError(int Row, string Field, string Message);
public record ImportResult(int Total, int Imported, int Failed, List<ImportError> Errors);

public static class AppJson
{
    public static readonly System.Text.Json.JsonSerializerOptions Options = new(System.Text.Json.JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
    public static string To<T>(T v) => System.Text.Json.JsonSerializer.Serialize(v, Options);
    public static T From<T>(string s) => System.Text.Json.JsonSerializer.Deserialize<T>(s, Options)!;
}

public static class DbExtensions
{
    public static async Task<T> GetAsync<T>(this IQueryable<T> q, Guid id, CancellationToken ct = default) where T : Entity =>
        await q.FirstOrDefaultAsync(e => e.Id == id, ct) ?? throw new NotFoundException(typeof(T).Name);

    /// <summary>Refuses the save when someone else changed the record after the user opened it.</summary>
    public static void CheckVersion<T>(this IAppDbContext db, T entity, uint? version) where T : AuditableEntity
    {
        if (version is null) return;
        if (entity.RowVersion != version) throw new BusinessException("Another user changed this record. Reload it and try again.");
        db.Entry(entity).Property(e => e.RowVersion).OriginalValue = version.Value;
    }
    public static string[] Csv(this string? s) => (s ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
