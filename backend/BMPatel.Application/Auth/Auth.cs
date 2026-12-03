using System.Security.Cryptography;
using System.Text;
using BMPatel.Application.Common;
using BMPatel.Domain.Entities;
using BMPatel.Domain.Security;
using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace BMPatel.Application.Auth;

public interface ITokenService { (string Token, DateTime ExpiresAt) CreateAccessToken(User user, string roleCode); }
public interface IEmailSender { Task SendAsync(string to, string subject, string body, CancellationToken ct = default); }
public interface IPermissionCache
{
    Task<HashSet<string>> ForRoleAsync(Guid roleId, CancellationToken ct = default);
    void Clear();
}
public interface IPasswordService { string Hash(string password); bool Verify(string hash, string password); }
public class PasswordService : IPasswordService
{
    private readonly PasswordHasher<User> _hasher = new();
    public string Hash(string password) => _hasher.HashPassword(null!, password);
    public bool Verify(string hash, string password) => hash != "" && _hasher.VerifyHashedPassword(null!, hash, password) != PasswordVerificationResult.Failed;
}

public class LoginInput { public string UserName { get; set; } = ""; public string Password { get; set; } = ""; }
public class RefreshInput { public string RefreshToken { get; set; } = ""; }
public class ForgotInput { public string UserName { get; set; } = ""; }
public class ResetInput { public string Token { get; set; } = ""; public string NewPassword { get; set; } = ""; }
public class ChangePasswordInput { public string CurrentPassword { get; set; } = ""; public string NewPassword { get; set; } = ""; }
public record MeDto(Guid Id, string UserName, string FullName, string? Email, string RoleCode, string RoleName, bool MustChangePassword, Guid? StudentId, Guid? TeacherId, string[] Permissions);
public record AuthResult(string AccessToken, DateTime ExpiresAt, string RefreshToken, MeDto User);

public static class PasswordRules
{
    public static IRuleBuilderOptions<T, string> StrongPassword<T>(this IRuleBuilder<T, string> r) =>
        r.MinimumLength(8).WithMessage("Use at least 8 characters.").MaximumLength(100)
         .Matches("[A-Z]").WithMessage("Add a capital letter.").Matches("[a-z]").WithMessage("Add a small letter.").Matches("[0-9]").WithMessage("Add a number.");
}
public class LoginValidator : AbstractValidator<LoginInput> { public LoginValidator() { RuleFor(x => x.UserName).NotEmpty(); RuleFor(x => x.Password).NotEmpty(); } }
public class ResetValidator : AbstractValidator<ResetInput> { public ResetValidator() { RuleFor(x => x.Token).NotEmpty(); RuleFor(x => x.NewPassword).StrongPassword(); } }
public class ChangePasswordValidator : AbstractValidator<ChangePasswordInput> { public ChangePasswordValidator() { RuleFor(x => x.CurrentPassword).NotEmpty(); RuleFor(x => x.NewPassword).StrongPassword().NotEqual(x => x.CurrentPassword).WithMessage("The new password must be different."); } }

public class UnauthorizedException(string message) : Exception(message);

public class AuthService(IAppDbContext db, IPasswordService passwords, ITokenService tokens, IPermissionCache perms, IAuditService audit, IEmailSender email, ICurrentUser me)
{
    private const int MaxFailures = 5;
    private static readonly TimeSpan Lockout = TimeSpan.FromMinutes(15), RefreshLife = TimeSpan.FromDays(7);

    public async Task<AuthResult> LoginAsync(LoginInput i, CancellationToken ct)
    {
        var name = i.UserName.Trim().ToLowerInvariant();
        var u = await db.Set<User>().Include(x => x.Role).FirstOrDefaultAsync(x => x.UserName == name, ct);
        const string bad = "The user name or password is not correct.";
        if (u is null) { passwords.Hash(i.Password); throw new UnauthorizedException(bad); }
        if (u.LockedUntil > DateTime.UtcNow) throw new UnauthorizedException("This account is locked for 15 minutes after too many wrong passwords.");
        if (!passwords.Verify(u.PasswordHash, i.Password))
        {
            u.FailedLogins++;
            if (u.FailedLogins >= MaxFailures) { u.LockedUntil = DateTime.UtcNow + Lockout; u.FailedLogins = 0; }
            audit.Log("LoginFailed", "User", u.Id, $"Wrong password for {u.UserName}");
            await db.SaveChangesAsync(ct);
            throw new UnauthorizedException(bad);
        }
        if (!u.IsActive || !u.Role.IsActive) throw new UnauthorizedException("This account is not active. Contact the school office.");
        u.FailedLogins = 0; u.LockedUntil = null; u.LastLoginAt = DateTime.UtcNow;
        audit.Log("Login", "User", u.Id, $"{u.UserName} signed in");
        return await IssueAsync(u, Guid.NewGuid(), ct);
    }

    /// <summary>Each refresh token works once. If a used token comes back, the whole sign-in is cancelled, because it may be stolen.</summary>
    public async Task<AuthResult> RefreshAsync(string token, CancellationToken ct)
    {
        var hash = Sha(token);
        var t = await db.Set<RefreshToken>().Include(x => x.User).ThenInclude(u => u.Role).FirstOrDefaultAsync(x => x.TokenHash == hash, ct);
        if (t is null || t.ExpiresAt < DateTime.UtcNow) throw new UnauthorizedException("Your session has ended. Please sign in again.");
        var claimed = await db.Set<RefreshToken>().Where(x => x.Id == t.Id && x.RevokedAt == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, DateTime.UtcNow), ct);
        if (claimed == 0)
        {
            await db.Set<RefreshToken>().Where(x => x.FamilyId == t.FamilyId && x.RevokedAt == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, DateTime.UtcNow), ct);
            throw new UnauthorizedException("Your session has ended. Please sign in again.");
        }
        if (!t.User.IsActive || t.User.IsDeleted || !t.User.Role.IsActive) throw new UnauthorizedException("This account is not active.");
        return await IssueAsync(t.User, t.FamilyId, ct);
    }

    public async Task LogoutAsync(string token, CancellationToken ct)
    {
        var hash = Sha(token);
        var t = await db.Set<RefreshToken>().FirstOrDefaultAsync(x => x.TokenHash == hash, ct);
        if (t is not null) await db.Set<RefreshToken>().Where(x => x.FamilyId == t.FamilyId && x.RevokedAt == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, DateTime.UtcNow), ct);
    }

    /// <summary>Always reports success, so nobody can use it to find out which accounts exist.</summary>
    public async Task ForgotAsync(ForgotInput i, string resetUrlBase, CancellationToken ct)
    {
        var name = i.UserName.Trim().ToLowerInvariant();
        var u = await db.Set<User>().FirstOrDefaultAsync(x => x.IsActive && (x.UserName == name || x.Email == name), ct);
        if (u is null) return;
        if (u.Email is null) { audit.Log("ForgotPassword", "User", u.Id, $"{u.UserName} asked for a password reset but has no email address"); await db.SaveChangesAsync(ct); return; }
        var token = NewToken();
        db.Set<PasswordResetToken>().Add(new() { UserId = u.Id, TokenHash = Sha(token), ExpiresAt = DateTime.UtcNow.AddMinutes(30) });
        audit.Log("ForgotPassword", "User", u.Id, $"{u.UserName} asked for a password reset");
        await db.SaveChangesAsync(ct);
        await email.SendAsync(u.Email, "Reset your BM Patel Smart OMR password", $"Hello {u.FullName},\n\nOpen this link within 30 minutes to choose a new password:\n{resetUrlBase}/reset-password?token={Uri.EscapeDataString(token)}\n\nIf you did not ask for this, ignore this message.", ct);
    }

    public async Task ResetAsync(ResetInput i, CancellationToken ct)
    {
        var hash = Sha(i.Token);
        var t = await db.Set<PasswordResetToken>().Include(x => x.User).FirstOrDefaultAsync(x => x.TokenHash == hash && x.UsedAt == null && x.ExpiresAt > DateTime.UtcNow, ct)
            ?? throw new FieldErrorException("token", "This reset link is invalid or has expired. Ask for a new one.");
        t.UsedAt = DateTime.UtcNow;
        await SetPasswordAsync(t.User, i.NewPassword, "PasswordReset", ct);
    }

    public async Task ChangePasswordAsync(ChangePasswordInput i, CancellationToken ct)
    {
        var u = await db.Set<User>().GetAsync(me.UserId!.Value, ct);
        if (!passwords.Verify(u.PasswordHash, i.CurrentPassword)) throw new FieldErrorException("currentPassword", "The current password is not correct.");
        await SetPasswordAsync(u, i.NewPassword, "PasswordChanged", ct);
    }

    private async Task SetPasswordAsync(User u, string password, string action, CancellationToken ct)
    {
        u.PasswordHash = passwords.Hash(password); u.MustChangePassword = false; u.FailedLogins = 0; u.LockedUntil = null; u.SecurityStamp = Guid.NewGuid().ToString("N");
        audit.Log(action, "User", u.Id, $"{u.UserName} set a new password");
        await db.SaveChangesAsync(ct);
        await db.Set<RefreshToken>().Where(x => x.UserId == u.Id && x.RevokedAt == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, DateTime.UtcNow), ct);
    }

    public async Task<MeDto> MeAsync(CancellationToken ct) =>
        await ToMeAsync(await db.Set<User>().Include(u => u.Role).GetAsync(me.UserId!.Value, ct), ct);

    private async Task<MeDto> ToMeAsync(User u, CancellationToken ct) =>
        new(u.Id, u.UserName, u.FullName, u.Email, u.Role.Code, u.Role.Name, u.MustChangePassword, u.StudentId, u.TeacherId, [.. await perms.ForRoleAsync(u.RoleId, ct)]);

    private async Task<AuthResult> IssueAsync(User u, Guid family, CancellationToken ct)
    {
        var (access, exp) = tokens.CreateAccessToken(u, u.Role.Code);
        var refresh = NewToken();
        db.Set<RefreshToken>().Add(new() { UserId = u.Id, TokenHash = Sha(refresh), FamilyId = family, CreatedAt = DateTime.UtcNow, ExpiresAt = DateTime.UtcNow + RefreshLife });
        await db.SaveChangesAsync(ct);
        return new(access, exp, refresh, await ToMeAsync(u, ct));
    }

    private static string NewToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)).Replace('+', '-').Replace('/', '_');
    private static string Sha(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
}
