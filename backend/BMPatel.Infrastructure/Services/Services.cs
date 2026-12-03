using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Mail;
using System.Text;
using BMPatel.Application.Auth;
using BMPatel.Application.Common;
using BMPatel.Application.Scanning;
using BMPatel.Domain.Entities;
using BMPatel.Domain.Security;
using BMPatel.Domain.Services;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace BMPatel.Infrastructure.Services;

/// <summary>Keeps files outside the web root. Names are random, so user input never becomes a path.</summary>
public class FileStorage(string root) : IFileStorage
{
    private readonly string _root = Path.GetFullPath(root);
    public async Task<string> SaveAsync(string area, string fileName, Stream content, CancellationToken ct = default)
    {
        var rel = $"{area}/{DateTime.UtcNow:yyyyMM}/{Guid.NewGuid():N}{Path.GetExtension(fileName).ToLowerInvariant()}";
        var full = Full(rel);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        await using var f = File.Create(full);
        await content.CopyToAsync(f, ct);
        return rel;
    }
    public Task<string> SaveAsync(string area, string fileName, byte[] content, CancellationToken ct = default) => SaveAsync(area, fileName, new MemoryStream(content), ct);
    public Stream OpenRead(string path) => File.OpenRead(Full(path));
    public Task<byte[]> ReadAsync(string path, CancellationToken ct = default) => File.ReadAllBytesAsync(Full(path), ct);
    public bool Exists(string? path) => path is not null && File.Exists(Full(path));
    private string Full(string rel)
    {
        var full = Path.GetFullPath(Path.Combine(_root, rel));
        if (!full.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("The path is outside the storage folder.");
        return full;
    }
}

public class ExcelService : IExcelService
{
    private static readonly XLColor Head = XLColor.FromHtml("#1769AA");
    private static string Safe(string s) => new string(s.Where(c => !"[]*?/\\:".Contains(c)).ToArray()) is { Length: > 31 } t ? t[..31] : new string(s.Where(c => !"[]*?/\\:".Contains(c)).ToArray());
    private static XLCellValue Cell(object? v) => v switch
    {
        null => Blank.Value, bool b => b ? "Yes" : "No", int n => n, long n => n, decimal d => d, double d => d, DateOnly d => d.ToString("dd-MM-yyyy"), DateTime d => d.ToLocalTime(), TimeOnly t => t.ToString("HH:mm"),
        // A leading = + - @ could run as a formula when the file is opened, so such text gets a quote in front.
        _ => v.ToString() is { Length: > 0 } s && "=+-@".Contains(s[0]) ? "'" + s : v.ToString() ?? "",
    };
    private static void Header(IXLRange r) { r.Style.Font.Bold = true; r.Style.Font.FontColor = XLColor.White; r.Style.Fill.BackgroundColor = Head; }

    public byte[] Export(string sheetName, string title, IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<object?>> rows)
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet(Safe(sheetName));
        for (var c = 0; c < headers.Count; c++) ws.Cell(1, c + 1).Value = headers[c];
        var r = 2;
        foreach (var row in rows) { for (var c = 0; c < row.Count; c++) ws.Cell(r, c + 1).Value = Cell(row[c]); r++; }
        Header(ws.Range(1, 1, 1, headers.Count));
        ws.SheetView.FreezeRows(1); ws.Range(1, 1, Math.Max(1, r - 1), headers.Count).SetAutoFilter();
        ws.Columns().AdjustToContents(1, Math.Min(r, 200), 8, 60);
        return Save(wb);
    }
    public byte[] Template(string sheetName, IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<object?>> samples, string notes)
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet(Safe(sheetName));
        for (var c = 0; c < headers.Count; c++) { ws.Cell(1, c + 1).Value = headers[c]; ws.Column(c + 1).Style.NumberFormat.Format = "@"; }
        var r = 2;
        foreach (var s in samples) { for (var c = 0; c < s.Count; c++) ws.Cell(r, c + 1).Value = s[c]?.ToString() ?? ""; r++; }
        Header(ws.Range(1, 1, 1, headers.Count));
        ws.SheetView.FreezeRows(1); ws.Columns().AdjustToContents(1, 5, 12, 60);
        var n = wb.AddWorksheet("Notes"); n.Cell(1, 1).Value = notes; n.Column(1).Width = 100; n.Cell(1, 1).Style.Alignment.WrapText = true;
        return Save(wb);
    }
    public List<(int RowNo, Dictionary<string, string> Cells)> Read(Stream stream)
    {
        try
        {
            using var ms = new MemoryStream(); stream.CopyTo(ms); ms.Position = 0;
            using var wb = new XLWorkbook(ms);
            var ws = wb.Worksheet(1);
            var used = ws.RangeUsed();
            if (used is null) return [];
            if (used.RowCount() > 5001) throw new FieldErrorException("file", "Import at most 5000 rows at a time.");
            var heads = used.FirstRow().Cells().Select(c => c.GetString().Replace(" ", "").ToLowerInvariant()).ToList();
            return used.Rows().Skip(1).Select(r => (r.RowNumber(), r.Cells().Select((c, i) => (heads[i], Text(c))).Where(x => x.Item1 != "").GroupBy(x => x.Item1).ToDictionary(g => g.Key, g => g.First().Item2))).Where(x => x.Item2.Values.Any(v => v != "")).ToList();
        }
        catch (Exception e) when (e is not FieldErrorException) { throw new FieldErrorException("file", "This is not a readable Excel (.xlsx) file."); }
    }
    private static string Text(IXLCell c) => c.Value.IsDateTime ? c.GetDateTime().ToString("yyyy-MM-dd") : c.GetFormattedString().Trim();
    private static byte[] Save(XLWorkbook wb) { using var ms = new MemoryStream(); wb.SaveAs(ms); return ms.ToArray(); }
}

public class AuditService(IAppDbContext db, ICurrentUser me) : IAuditService
{
    public void Log(string action, string entityType, object? entityId, string summary, object? details = null) => db.Set<AuditLog>().Add(new()
    {
        At = DateTime.UtcNow, UserId = me.UserId, UserName = me.UserName is "" ? "system" : me.UserName, IpAddress = me.Ip, Action = action, EntityType = entityType, EntityId = entityId?.ToString(), Summary = summary.Length > 2000 ? summary[..2000] : summary, Changes = details is null ? null : AppJson.To(details),
    });
}

public class Notifier(IAppDbContext db, ICurrentUser me) : INotifier
{
    public async Task NotifyPermissionAsync(string permission, string title, string message, string? link = null, CancellationToken ct = default)
    {
        var ids = await db.Set<User>().Where(u => u.IsActive && u.Id != me.UserId && db.Set<RolePermission>().Any(rp => rp.RoleId == u.RoleId && rp.Permission.Code == permission)).Select(u => u.Id).ToListAsync(ct);
        foreach (var id in ids) await NotifyUserAsync(id, title, message, link, ct);
    }
    public Task NotifyUserAsync(Guid userId, string title, string message, string? link = null, CancellationToken ct = default)
    {
        db.Set<Notification>().Add(new() { UserId = userId, Title = title, Message = message.Length > 1000 ? message[..1000] : message, Link = link, CreatedAt = DateTime.UtcNow });
        return Task.CompletedTask;
    }
}

public class PermissionCache(IServiceProviderAccessor sp, IMemoryCache cache) : IPermissionCache
{
    private static CancellationTokenSource _reset = new();
    public async Task<HashSet<string>> ForRoleAsync(Guid roleId, CancellationToken ct = default)
    {
        if (cache.TryGetValue(("perms", roleId), out HashSet<string>? p)) return p!;
        var db = sp.Db;
        p = (await db.Set<RolePermission>().Where(r => r.RoleId == roleId).Select(r => r.Permission.Code).ToListAsync(ct)).ToHashSet();
        cache.Set(("perms", roleId), p, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1) }.AddExpirationToken(new Microsoft.Extensions.Primitives.CancellationChangeToken(_reset.Token)));
        return p;
    }
    public void Clear() { var old = Interlocked.Exchange(ref _reset, new()); old.Cancel(); }
}
/// <summary>Gives the permission cache the database context of the current request.</summary>
public interface IServiceProviderAccessor { IAppDbContext Db { get; } }
public class ServiceProviderAccessor(IAppDbContext db) : IServiceProviderAccessor { public IAppDbContext Db => db; }

/// <summary>Sends by SMTP when it is configured. Otherwise saves the message as a text file for the administrator.</summary>
public class EmailSender(IConfiguration cfg, IFileStorage files, ILogger<EmailSender> log) : IEmailSender
{
    public async Task SendAsync(string to, string subject, string body, CancellationToken ct = default)
    {
        var host = cfg["Smtp:Host"];
        if (string.IsNullOrEmpty(host))
        {
            var path = await files.SaveAsync("mail-outbox", "mail.txt", Encoding.UTF8.GetBytes($"To: {to}\nSubject: {subject}\n\n{body}"), ct);
            log.LogWarning("SMTP is not configured. The message was saved to storage/{Path}", path);
            return;
        }
        using var c = new SmtpClient(host, cfg.GetValue("Smtp:Port", 587)) { EnableSsl = cfg.GetValue("Smtp:Ssl", true), Credentials = new System.Net.NetworkCredential(cfg["Smtp:User"], cfg["Smtp:Password"]) };
        using var m = new MailMessage(cfg["Smtp:From"] ?? cfg["Smtp:User"]!, to, subject, body);
        await c.SendMailAsync(m, ct);
    }
}

public class OmrWorkerClient(HttpClient http) : IOmrWorker
{
    private static MultipartFormDataContent Form(byte[] file, string name)
    {
        var part = new ByteArrayContent(file); part.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return new MultipartFormDataContent { { part, "file", "scan" + Path.GetExtension(name) } };
    }
    private static async Task<T> ReadAsync<T>(HttpResponseMessage r, CancellationToken ct)
    {
        if (!r.IsSuccessStatusCode) throw new InvalidOperationException($"The OMR worker answered {(int)r.StatusCode}: {await r.Content.ReadAsStringAsync(ct)}");
        return (await r.Content.ReadFromJsonAsync<T>(AppJson.Options, ct))!;
    }
    private sealed record Pages(int Count);
    public async Task<int> PageCountAsync(byte[] file, string name, CancellationToken ct)
    {
        using var f = Form(file, name); using var r = await http.PostAsync("pages", f, ct);
        return (await ReadAsync<Pages>(r, ct)).Count;
    }
    public async Task<WorkerPage> ProcessAsync(byte[] file, string name, int page, OmrLayout layout, WorkerOptions options, CancellationToken ct)
    {
        using var f = Form(file, name);
        f.Add(new StringContent(page.ToString()), "page"); f.Add(new StringContent(AppJson.To(layout)), "layout"); f.Add(new StringContent(AppJson.To(options)), "options");
        using var r = await http.PostAsync("process", f, ct);
        return await ReadAsync<WorkerPage>(r, ct);
    }
    public async Task<bool> HealthyAsync(CancellationToken ct)
    {
        try { using var r = await http.GetAsync("health", ct); return r.IsSuccessStatusCode; } catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return false; }
    }
}
