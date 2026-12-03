using System.Security.Claims;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using BMPatel.Api;
using BMPatel.Application.Analytics;
using BMPatel.Application.Auth;
using BMPatel.Application.Common;
using BMPatel.Application.Documents;
using BMPatel.Application.Exams;
using BMPatel.Application.Masters;
using BMPatel.Application.Omr;
using BMPatel.Application.People;
using BMPatel.Application.Questions;
using BMPatel.Application.Results;
using BMPatel.Application.Scanning;
using BMPatel.Infrastructure.Data;
using BMPatel.Infrastructure.Pdf;
using BMPatel.Infrastructure.Seed;
using BMPatel.Infrastructure.Services;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
// Local secrets come first; environment variables can still override them.
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: false).AddEnvironmentVariables().AddCommandLine(args);
var cfg = builder.Configuration;
builder.Host.UseSerilog((ctx, lc) => lc.ReadFrom.Configuration(ctx.Configuration).WriteTo.Console().WriteTo.File(Path.Combine(AppPaths.Root(cfg), "logs", "api-.log"), rollingInterval: RollingInterval.Day, retainedFileCountLimit: 30));

var conn = cfg.GetConnectionString("Default") ?? throw new InvalidOperationException("ConnectionStrings:Default is not set. Run scripts/db-init.ps1 or set ConnectionStrings__Default.");
var jwtKey = cfg["Jwt:Key"] is { Length: >= 32 } k ? k : throw new InvalidOperationException("Jwt:Key is not set, or is shorter than 32 characters.");

var s = builder.Services;
s.AddHttpContextAccessor();
s.AddMemoryCache();
s.AddScoped<ICurrentUser, CurrentUser>();
s.AddDbContext<AppDbContext>(o => o.UseNpgsql(conn, n => n.CommandTimeout(60)).UseSnakeCaseNamingConvention());
s.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());
s.AddSingleton<IFileStorage>(_ => new FileStorage(Path.Combine(AppPaths.Root(cfg), "storage")));
s.AddSingleton<IPdfService>(sp => new PdfService(sp.GetRequiredService<IFileStorage>(), Path.Combine(AppPaths.Root(cfg), "assets")));
s.AddSingleton<IExcelService, ExcelService>();
s.AddSingleton<IPasswordService, PasswordService>();
s.AddSingleton<ITokenService>(new TokenService(jwtKey));
s.AddScoped<IServiceProviderAccessor, ServiceProviderAccessor>();
s.AddScoped<IPermissionCache, PermissionCache>();
s.AddScoped<IAuditService, AuditService>();
s.AddScoped<INotifier, Notifier>();
s.AddScoped<IEmailSender, EmailSender>();
s.AddScoped<ISettings, SettingsService>();
s.AddHttpClient<IOmrWorker, OmrWorkerClient>(c => { c.BaseAddress = new Uri(cfg["OmrWorker:Url"] ?? "http://127.0.0.1:8100/"); c.Timeout = TimeSpan.FromMinutes(3); c.DefaultRequestHeaders.Add("X-Api-Key", cfg["OmrWorker:ApiKey"] ?? ""); });
foreach (var t in new[]
{
    typeof(AuthService), typeof(AcademicYearService), typeof(ClassService), typeof(DivisionService), typeof(BatchService), typeof(SubjectService), typeof(ChapterService), typeof(TopicService), typeof(ExamTypeService), typeof(PatternService), typeof(ScannerService),
    typeof(StudentService), typeof(TeacherService), typeof(UserService), typeof(RoleService), typeof(QuestionService), typeof(ExamService), typeof(PaperService), typeof(OmrService), typeof(ScanService), typeof(ResultService), typeof(AnalyticsService), typeof(DbSeeder),
}) s.AddScoped(t);
s.AddValidatorsFromAssemblyContaining<LoginValidator>();

s.AddControllers(o => o.Filters.Add<ValidationFilter>()).AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
    .ConfigureApiBehaviorOptions(o => o.InvalidModelStateResponseFactory = c => new Microsoft.AspNetCore.Mvc.BadRequestObjectResult(new ApiError("Please correct the highlighted fields.", c.ModelState.Where(x => x.Value!.Errors.Count > 0).ToDictionary(x => ErrorMiddleware.Camel(x.Key.TrimStart('$', '.')), x => x.Value!.Errors.Select(e => "This value is not valid.").ToArray()))));
s.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.MapInboundClaims = false;
    o.TokenValidationParameters = new() { ValidIssuer = TokenService.Issuer, ValidAudience = TokenService.Issuer, IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)), ClockSkew = TimeSpan.FromSeconds(30), NameClaimType = "sub", RoleClaimType = "role" };
    o.Events = new() { OnTokenValidated = TokenService.CheckStillValidAsync };
});
// Every endpoint needs a signed-in user unless it says otherwise.
s.AddAuthorization(o => o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
s.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
s.AddScoped<IAuthorizationHandler, PermissionHandler>();
s.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.AddPolicy("login", c => RateLimitPartition.GetFixedWindowLimiter(c.Connection.RemoteIpAddress?.ToString() ?? "?", _ => new() { PermitLimit = cfg.GetValue("RateLimit:LoginPerMinute", 20), Window = TimeSpan.FromMinutes(1) }));
});
s.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(cfg.GetSection("Cors:Origins").Get<string[]>() ?? ["http://localhost:5180"]).AllowAnyHeader().AllowAnyMethod().WithExposedHeaders("Content-Disposition")));
s.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(o => o.MultipartBodyLengthLimit = 300L * 1024 * 1024);
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 300L * 1024 * 1024);
s.AddEndpointsApiExplorer();
s.AddSwaggerGen(o =>
{
    o.SwaggerDoc("v1", new() { Title = "BM Patel Smart OMR API", Version = "v1" });
    o.CustomSchemaIds(t => t.FullName!.Replace("+", "."));
    o.AddSecurityDefinition("Bearer", new() { Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT" });
    o.AddSecurityRequirement(new() { [new() { Reference = new() { Type = ReferenceType.SecurityScheme, Id = "Bearer" } }] = [] });
});
s.AddHealthChecks();
if (cfg.GetValue("Background:Enabled", true)) { s.AddHostedService<ScanProcessor>(); s.AddHostedService<FolderWatcher>(); }

var app = builder.Build();
// Logging wraps the error handler, so that the log shows the real status code.
app.UseSerilogRequestLogging(o => o.EnrichDiagnosticContext = (d, c) => d.Set("User", c.User.FindFirst("uname")?.Value ?? "-"));
app.UseMiddleware<ErrorMiddleware>();
app.Use((c, next) =>
{
    c.Response.Headers.XContentTypeOptions = "nosniff"; c.Response.Headers.XFrameOptions = "SAMEORIGIN"; c.Response.Headers["Referrer-Policy"] = "no-referrer";
    // Exam data must not stay in shared browser or proxy caches.
    if (c.Request.Path.StartsWithSegments("/api")) c.Response.Headers.CacheControl = "no-store";
    return next();
});
if (app.Environment.IsDevelopment() || cfg.GetValue("Swagger:Enabled", false)) { app.UseSwagger(); app.UseSwaggerUI(); }
app.UseCors();
// In production the built website is served from wwwroot.
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.MapControllers();
app.MapHealthChecks("/api/health").AllowAnonymous();
app.MapFallback("/api/{**path}", () => Results.NotFound(new ApiError("This address does not exist."))).AllowAnonymous();
if (File.Exists(Path.Combine(app.Environment.WebRootPath ?? "wwwroot", "index.html"))) app.MapFallbackToFile("index.html").AllowAnonymous();

using (var scope = app.Services.CreateScope())
{
    if (cfg.GetValue("Database:Migrate", true)) await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
    if (cfg.GetValue("Database:Seed", true)) await scope.ServiceProvider.GetRequiredService<DbSeeder>().RunAsync(cfg.GetValue("Seed:Demo", false), cfg["Seed:OwnerPassword"]);
}
app.Run();

public partial class Program;
