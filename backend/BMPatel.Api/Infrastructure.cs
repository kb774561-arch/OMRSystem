using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using BMPatel.Application.Auth;
using BMPatel.Application.Common;
using BMPatel.Application.Scanning;
using BMPatel.Domain.Entities;
using BMPatel.Infrastructure.Data;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Npgsql;

namespace BMPatel.Api;

public static class AppPaths
{
    /// <summary>The project folder (holds storage, assets and logs). Set App:Root when the app runs somewhere else.</summary>
    public static string Root(IConfiguration cfg)
    {
        if (cfg["App:Root"] is { Length: > 0 } r) return Path.GetFullPath(r);
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent) if (Directory.Exists(Path.Combine(d.FullName, "assets", "fonts"))) return d.FullName;
        throw new InvalidOperationException("App:Root is not set and the assets folder was not found.");
    }
}

public record ApiError(string Message, Dictionary<string, string[]>? Errors = null);

public class CurrentUser(IHttpContextAccessor http) : ICurrentUser
{
    private ClaimsPrincipal? P => http.HttpContext?.User;
    private Guid? Id(string c) => Guid.TryParse(P?.FindFirst(c)?.Value, out var g) ? g : null;
    public Guid? UserId => Id("sub");
    public string UserName => P?.FindFirst("uname")?.Value ?? "";
    public string FullName => P?.FindFirst("name")?.Value ?? "";
    public string RoleCode => P?.FindFirst("role")?.Value ?? "";
    public Guid? TeacherId => Id("tid");
    public Guid? StudentId => Id("sid");
    public string? Ip => http.HttpContext?.Connection.RemoteIpAddress?.ToString();
    public bool Has(string permission) => http.HttpContext?.Items["perms"] is HashSet<string> p && p.Contains(permission);
}

public class TokenService(string key) : ITokenService
{
    public const string Issuer = "bmpatel-smart-omr";
    public (string Token, DateTime ExpiresAt) CreateAccessToken(User u, string roleCode)
    {
        var exp = DateTime.UtcNow.AddMinutes(30);
        List<Claim> c = [new("sub", u.Id.ToString()), new("uname", u.UserName), new("name", u.FullName), new("role", roleCode), new("rid", u.RoleId.ToString()), new("stamp", u.SecurityStamp)];
        if (u.TeacherId is { } t) c.Add(new("tid", t.ToString()));
        if (u.StudentId is { } s) c.Add(new("sid", s.ToString()));
        var cred = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)), SecurityAlgorithms.HmacSha256);
        return (new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(Issuer, Issuer, c, expires: exp, signingCredentials: cred)), exp);
    }

    /// <summary>Rejects tokens of disabled users, and tokens issued before a password or role change. Also loads the permissions of this request.</summary>
    public static async Task CheckStillValidAsync(TokenValidatedContext c)
    {
        var sp = c.HttpContext.RequestServices;
        if (!Guid.TryParse(c.Principal?.FindFirst("sub")?.Value, out var id)) { c.Fail("No user."); return; }
        var cache = sp.GetRequiredService<IMemoryCache>();
        var info = await cache.GetOrCreateAsync(("stamp", id), async e =>
        {
            e.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(15);
            return await sp.GetRequiredService<AppDbContext>().Users.Where(u => u.Id == id && u.IsActive && u.Role.IsActive).Select(u => new { u.SecurityStamp, u.RoleId }).FirstOrDefaultAsync();
        });
        // The saved copy may be older than a password change made seconds ago, so a mismatch is checked again in the database.
        if (info is not null && info.SecurityStamp != c.Principal!.FindFirst("stamp")?.Value)
        {
            info = await sp.GetRequiredService<AppDbContext>().Users.Where(u => u.Id == id && u.IsActive && u.Role.IsActive).Select(u => new { u.SecurityStamp, u.RoleId }).FirstOrDefaultAsync();
            cache.Remove(("stamp", id));
        }
        if (info is null || info.SecurityStamp != c.Principal!.FindFirst("stamp")?.Value) { c.Fail("The session is no longer valid."); return; }
        c.HttpContext.Items["perms"] = await sp.GetRequiredService<IPermissionCache>().ForRoleAsync(info.RoleId);
    }
}

// ---------- permissions ----------
/// <summary>The user needs at least one of the listed permissions.</summary>
public class HasAttribute(params string[] permissions) : AuthorizeAttribute("perm:" + string.Join('|', permissions));
public record PermissionRequirement(string[] Permissions) : IAuthorizationRequirement;
public class PermissionPolicyProvider(IOptions<AuthorizationOptions> o) : DefaultAuthorizationPolicyProvider(o)
{
    public override async Task<AuthorizationPolicy?> GetPolicyAsync(string name) => name.StartsWith("perm:")
        ? new AuthorizationPolicyBuilder().RequireAuthenticatedUser().AddRequirements(new PermissionRequirement(name[5..].Split('|'))).Build() : await base.GetPolicyAsync(name);
}
public class PermissionHandler(ICurrentUser me) : AuthorizationHandler<PermissionRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext c, PermissionRequirement r)
    {
        if (r.Permissions.Any(me.Has)) c.Succeed(r);
        return Task.CompletedTask;
    }
}

// ---------- validation and errors ----------
public class ValidationFilter(IServiceProvider sp) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext c, ActionExecutionDelegate next)
    {
        foreach (var arg in c.ActionArguments.Values.Where(a => a is not null))
        {
            if (sp.GetService(typeof(IValidator<>).MakeGenericType(arg!.GetType())) is not IValidator v) continue;
            var r = await v.ValidateAsync(new ValidationContext<object>(arg), c.HttpContext.RequestAborted);
            if (r.IsValid) continue;
            c.Result = new BadRequestObjectResult(new ApiError("Please correct the highlighted fields.", r.Errors.GroupBy(e => ErrorMiddleware.Camel(e.PropertyName)).ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).Distinct().ToArray())));
            return;
        }
        await next();
    }
}

public class ErrorMiddleware(RequestDelegate next, ILogger<ErrorMiddleware> log)
{
    public static string Camel(string s) => string.Join('.', s.Split('.').Select(p => p.Length == 0 ? p : char.ToLowerInvariant(p[0]) + p[1..]));
    public async Task InvokeAsync(HttpContext c)
    {
        try { await next(c); }
        catch (OperationCanceledException) when (c.RequestAborted.IsCancellationRequested) { }
        catch (Exception e)
        {
            if (c.Response.HasStarted) { log.LogError(e, "Error after the response started"); throw; }
            var (code, err) = e switch
            {
                FieldErrorException f => (400, new ApiError(f.Message, f.Errors)),
                UnauthorizedException u => (401, new ApiError(u.Message)),
                ForbiddenException f => (403, new ApiError(f.Message)),
                NotFoundException n => (404, new ApiError(n.Message)),
                BusinessException b => (409, new ApiError(b.Message)),
                DbUpdateConcurrencyException => (409, new ApiError("Another user changed this record. Reload it and try again.")),
                DbUpdateException { InnerException: PostgresException { SqlState: "23505" } } => (409, new ApiError("This record already exists, or someone else just saved the same change.")),
                DbUpdateException { InnerException: PostgresException { SqlState: "23503" } } => (409, new ApiError("This record is linked to other data.")),
                BadHttpRequestException b => (b.StatusCode, new ApiError("The request could not be read.")),
                _ => (500, new ApiError("Something went wrong on the server. Please try again.")),
            };
            if (code == 500) log.LogError(e, "Unhandled error on {Path}", c.Request.Path);
            c.Response.Clear();
            c.Response.StatusCode = code;
            await c.Response.WriteAsJsonAsync(err);
        }
    }
}

// ---------- background work ----------
/// <summary>Reads queued scan files one after another. The queue lives in the database, so a restart loses nothing.</summary>
public class ScanProcessor(IServiceScopeFactory scopes, IConfiguration cfg, ILogger<ScanProcessor> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await Task.Yield();
        try { using var s = scopes.CreateScope(); await s.ServiceProvider.GetRequiredService<ScanService>().RecoverAsync(ct); } catch (Exception e) when (e is not OperationCanceledException) { log.LogError(e, "Could not recover the scan queue"); }
        var lanes = Math.Clamp(cfg.GetValue("OmrWorker:Parallel", 2), 1, 8);
        await Task.WhenAll(Enumerable.Range(0, lanes).Select(_ => LaneAsync(ct)));
    }
    private async Task LaneAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var worked = false;
            try
            {
                using var s = scopes.CreateScope();
                // Wait while the worker is down. Files stay queued instead of failing.
                if (await s.ServiceProvider.GetRequiredService<IOmrWorker>().HealthyAsync(ct)) worked = await s.ServiceProvider.GetRequiredService<ScanService>().ProcessNextAsync(ct);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception e) { log.LogError(e, "Scan processing error"); }
            if (!worked) try { await Task.Delay(2000, ct); } catch (OperationCanceledException) { return; }
        }
    }
}

/// <summary>Scan-to-folder: imports files a scanner saved, into the open batch of that scanner.</summary>
public class FolderWatcher(IServiceScopeFactory scopes, IConfiguration cfg, ILogger<FolderWatcher> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var inbox = Path.Combine(AppPaths.Root(cfg), "storage", "scan-inbox");
        while (!ct.IsCancellationRequested)
        {
            try { await SweepAsync(inbox, ct); } catch (OperationCanceledException) { return; } catch (Exception e) { log.LogError(e, "Scan folder error"); }
            try { await Task.Delay(3000, ct); } catch (OperationCanceledException) { return; }
        }
    }
    private async Task SweepAsync(string inbox, CancellationToken ct)
    {
        using var s = scopes.CreateScope();
        var db = s.ServiceProvider.GetRequiredService<AppDbContext>();
        foreach (var d in await db.ScannerDevices.Where(d => d.IsActive && d.WatchFolder != null).ToListAsync(ct))
        {
            var dir = Path.Combine(inbox, d.WatchFolder!); Directory.CreateDirectory(dir);
            var ready = Directory.GetFiles(dir).Where(f => File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddSeconds(-4)).Order().ToList();
            if (ready.Count == 0) continue;
            var batch = await db.ScanBatches.Where(b => b.ScannerDeviceId == d.Id && b.Status != BatchStatus.Closed).OrderByDescending(b => b.CreatedAt).FirstOrDefaultAsync(ct);
            if (batch is null) continue; // Files wait here until somebody starts a batch for this scanner.
            foreach (var f in ready)
            {
                var ok = true;
                try { await s.ServiceProvider.GetRequiredService<ScanService>().AddFileAsync(batch.Id, Path.GetFileName(f), await File.ReadAllBytesAsync(f, ct), ct); }
                catch (IOException) { continue; } // still being written
                catch (Exception e) when (e is FieldErrorException or BusinessException) { ok = false; log.LogWarning("{File} was refused: {Reason}", f, e.Message); db.ChangeTracker.Clear(); }
                var target = Path.Combine(dir, ok ? "imported" : "refused"); Directory.CreateDirectory(target);
                File.Move(f, Path.Combine(target, $"{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..6]}-{Path.GetFileName(f)}"));
            }
            await db.ScannerDevices.Where(x => x.Id == d.Id).ExecuteUpdateAsync(x => x.SetProperty(y => y.LastSeenAt, DateTime.UtcNow), ct);
        }
    }
}
