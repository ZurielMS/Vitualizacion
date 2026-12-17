using InfrastructureControlCenter.API.Extensions;
using InfrastructureControlCenter.Application.Common;
using InfrastructureControlCenter.Application.DTOs.Auth;
using InfrastructureControlCenter.Application.Interfaces;
using InfrastructureControlCenter.Domain.Entities;
using InfrastructureControlCenter.Infrastructure.Persistence;
using InfrastructureControlCenter.Security.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace InfrastructureControlCenter.API.Controllers;

[ApiController]
[Route("api/v1/auth")]
public sealed class AuthController(
    AppDbContext db,
    IPasswordHasher passwordHasher,
    IJwtTokenService jwtService,
    ITwoFactorService twoFactorService,
    ISecretProtector secretProtector,
    IResourceAuthorizationService authService,
    IAuditService auditService,
    IOptions<SecurityOptions> securityOptions,
    IWebHostEnvironment hostEnv) : ControllerBase
{
    private readonly SecurityOptions _secOpts = securityOptions.Value;

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<AuthResponse>> Login([FromBody] LoginRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Identifier) || string.IsNullOrWhiteSpace(request.Password))
            return BadRequest(new ApiErrorResponse("AUTH_INVALID_INPUT", "Usuario/correo y contraseña requeridos."));

        var normalized = request.Identifier.Trim().ToLowerInvariant();
        var user = await db.Users
            .FirstOrDefaultAsync(u => u.Username.ToLower() == normalized || u.Email.ToLower() == normalized, ct);

        var sourceIp = HttpContext.Connection.RemoteIpAddress?.ToString();

        if (user is null)
        {
            await auditService.RecordAsync(null, null, request.Identifier, sourceIp,
                "auth.login.failed", nameof(User), null, false, new { reason = "user_not_found" }, ct: ct);
            return Unauthorized(new ApiErrorResponse("AUTH_INVALID_CREDENTIALS", "Credenciales inválidas."));
        }

        if (!user.IsActive)
        {
            await auditService.RecordAsync(user.OrganizationId, user.Id, user.Username, sourceIp,
                "auth.login.blocked", nameof(User), user.Id.ToString(), false, new { reason = "inactive" }, ct: ct);
            return Unauthorized(new ApiErrorResponse("AUTH_USER_INACTIVE", "Usuario deshabilitado."));
        }

        if (user.LockoutEndUtc.HasValue && user.LockoutEndUtc > DateTime.UtcNow)
        {
            await auditService.RecordAsync(user.OrganizationId, user.Id, user.Username, sourceIp,
                "auth.login.locked", nameof(User), user.Id.ToString(), false, new { until = user.LockoutEndUtc }, ct: ct);
            return StatusCode(StatusCodes.Status423Locked,
                new ApiErrorResponse("AUTH_LOCKED", "Cuenta bloqueada temporalmente por múltiples intentos fallidos."));
        }

        if (!passwordHasher.Verify(request.Password, user.PasswordHash))
        {
            user.FailedLoginAttempts++;
            if (user.FailedLoginAttempts >= 5)
                user.LockoutEndUtc = DateTime.UtcNow.AddMinutes(15);

            await db.SaveChangesAsync(ct);
            await auditService.RecordAsync(user.OrganizationId, user.Id, user.Username, sourceIp,
                "auth.login.failed", nameof(User), user.Id.ToString(), false,
                new { attempts = user.FailedLoginAttempts }, ct: ct);

            return Unauthorized(new ApiErrorResponse("AUTH_INVALID_CREDENTIALS", "Credenciales inválidas."));
        }

        user.FailedLoginAttempts = 0;
        user.LockoutEndUtc = null;
        await db.SaveChangesAsync(ct);

        if (user.TwoFactorEnabled)
        {
            var challenge = jwtService.GenerateTwoFactorChallengeToken(user.Id);
            await auditService.RecordAsync(user.OrganizationId, user.Id, user.Username, sourceIp,
                "auth.login.2fa_required", nameof(User), user.Id.ToString(), true, ct: ct);

            return Ok(new AuthResponse(true, challenge, null, null, null, null));
        }

        var response = await IssueSessionAsync(user, sourceIp, ct);
        await auditService.RecordAsync(user.OrganizationId, user.Id, user.Username, sourceIp,
            "auth.login.succeeded", nameof(User), user.Id.ToString(), true, ct: ct);

        return Ok(response);
    }

    [HttpPost("verify-2fa")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<AuthResponse>> VerifyTwoFactor([FromBody] VerifyTwoFactorRequest request, CancellationToken ct)
    {
        var userId = jwtService.ValidateTwoFactorChallengeToken(request.TwoFactorToken);
        if (userId is null)
            return Unauthorized(new ApiErrorResponse("AUTH_INVALID_2FA_TOKEN", "Token de verificación expirado o inválido."));

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId.Value && u.IsActive, ct);
        if (user is null || !user.TwoFactorEnabled || string.IsNullOrEmpty(user.TwoFactorSecretEncrypted))
            return Unauthorized(new ApiErrorResponse("AUTH_2FA_NOT_CONFIGURED", "2FA no configurado para este usuario."));

        var secret = secretProtector.Unprotect(user.TwoFactorSecretEncrypted);
        var sourceIp = HttpContext.Connection.RemoteIpAddress?.ToString();

        if (!twoFactorService.VerifyCode(secret, request.Code))
        {
            await auditService.RecordAsync(user.OrganizationId, user.Id, user.Username, sourceIp,
                "auth.2fa.failed", nameof(User), user.Id.ToString(), false, ct: ct);
            return Unauthorized(new ApiErrorResponse("AUTH_INVALID_2FA_CODE", "Código de autenticación incorrecto."));
        }

        var response = await IssueSessionAsync(user, sourceIp, ct);
        await auditService.RecordAsync(user.OrganizationId, user.Id, user.Username, sourceIp,
            "auth.login.succeeded_2fa", nameof(User), user.Id.ToString(), true, ct: ct);

        return Ok(response);
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<AuthResponse>> Refresh([FromBody] RefreshTokenRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
            return Unauthorized(new ApiErrorResponse("AUTH_INVALID_REFRESH", "Refresh token requerido."));

        var tokenHash = jwtService.HashToken(request.RefreshToken);
        var session = await db.UserSessions
            .Include(s => s.User)
            .FirstOrDefaultAsync(s => s.RefreshTokenHash == tokenHash, ct);

        if (session is null || !session.IsActive || !session.User.IsActive)
            return Unauthorized(new ApiErrorResponse("AUTH_SESSION_EXPIRED", "Sesión expirada o revocada."));

        var newRawRefresh = jwtService.GenerateOpaqueToken();
        var newHash = jwtService.HashToken(newRawRefresh);

        session.RevokedAtUtc = DateTime.UtcNow;
        session.ReplacedByTokenHash = newHash;

        var nextSession = new UserSession
        {
            UserId = session.UserId,
            RefreshTokenHash = newHash,
            IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
            UserAgent = Request.Headers.UserAgent.ToString(),
            ExpiresAtUtc = DateTime.UtcNow.AddDays(_secOpts.RefreshTokenDays)
        };
        db.UserSessions.Add(nextSession);
        await db.SaveChangesAsync(ct);

        var profile = await authService.GetUserProfileAsync(session.UserId, ct);
        if (profile is null)
            return Unauthorized(new ApiErrorResponse("AUTH_USER_NOT_FOUND", "Usuario no disponible."));

        var (accessToken, expiresAt) = jwtService.GenerateAccessToken(
            profile.Id, profile.OrganizationId, profile.Username, profile.Roles, profile.Permissions);

        return Ok(new AuthResponse(false, null, accessToken, newRawRefresh, expiresAt, profile));
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout([FromBody] RefreshTokenRequest? request, CancellationToken ct)
    {
        var userId = User.GetUserId();
        var orgId = User.GetOrganizationId();
        var username = User.GetUsername();
        var sourceIp = HttpContext.Connection.RemoteIpAddress?.ToString();

        if (!string.IsNullOrWhiteSpace(request?.RefreshToken))
        {
            var hash = jwtService.HashToken(request.RefreshToken);
            var session = await db.UserSessions.FirstOrDefaultAsync(s => s.UserId == userId && s.RefreshTokenHash == hash, ct);
            if (session is not null && session.RevokedAtUtc is null)
                session.RevokedAtUtc = DateTime.UtcNow;
        }
        else
        {
            var activeSessions = await db.UserSessions
                .Where(s => s.UserId == userId && s.RevokedAtUtc == null)
                .ToListAsync(ct);
            foreach (var s in activeSessions)
                s.RevokedAtUtc = DateTime.UtcNow;
        }

        await db.SaveChangesAsync(ct);
        await auditService.RecordAsync(orgId, userId, username, sourceIp,
            "auth.logout", nameof(User), userId.ToString(), true, ct: ct);

        return NoContent();
    }

    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<ForgotPasswordResponse>> ForgotPassword([FromBody] ForgotPasswordRequest request, CancellationToken ct)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == email && u.IsActive, ct);

        string? devToken = null;
        if (user is not null)
        {
            var rawToken = jwtService.GenerateOpaqueToken(32);
            db.PasswordResetTokens.Add(new PasswordResetToken
            {
                UserId = user.Id,
                TokenHash = jwtService.HashToken(rawToken),
                ExpiresAtUtc = DateTime.UtcNow.AddMinutes(30)
            });
            await db.SaveChangesAsync(ct);

            await auditService.RecordAsync(user.OrganizationId, user.Id, user.Username,
                HttpContext.Connection.RemoteIpAddress?.ToString(),
                "auth.password_reset.requested", nameof(User), user.Id.ToString(), true, ct: ct);

            if (hostEnv.IsDevelopment())
                devToken = rawToken;
        }

        return Ok(new ForgotPasswordResponse(
            "Si el correo existe, se generó una solicitud de recuperación de contraseña válida por 30 minutos.",
            devToken));
    }

    [HttpPost("reset-password")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Token) || request.NewPassword.Length < 10)
            return BadRequest(new ApiErrorResponse("AUTH_WEAK_PASSWORD", "El token es obligatorio y la contraseña debe tener al menos 10 caracteres."));

        var hash = jwtService.HashToken(request.Token);
        var tokenEntity = await db.PasswordResetTokens
            .Include(t => t.User)
            .FirstOrDefaultAsync(t => t.TokenHash == hash, ct);

        if (tokenEntity is null || tokenEntity.UsedAtUtc is not null || tokenEntity.ExpiresAtUtc <= DateTime.UtcNow)
            return BadRequest(new ApiErrorResponse("AUTH_INVALID_RESET_TOKEN", "El token de recuperación es inválido o expiró."));

        tokenEntity.UsedAtUtc = DateTime.UtcNow;
        tokenEntity.User.PasswordHash = passwordHasher.Hash(request.NewPassword);
        tokenEntity.User.FailedLoginAttempts = 0;
        tokenEntity.User.LockoutEndUtc = null;

        var activeSessions = await db.UserSessions
            .Where(s => s.UserId == tokenEntity.UserId && s.RevokedAtUtc == null)
            .ToListAsync(ct);
        foreach (var s in activeSessions)
            s.RevokedAtUtc = DateTime.UtcNow;

        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(tokenEntity.User.OrganizationId, tokenEntity.UserId, tokenEntity.User.Username,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "auth.password_reset.completed", nameof(User), tokenEntity.UserId.ToString(), true, ct: ct);

        return NoContent();
    }

    [HttpPost("change-password")]
    [Authorize]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.NewPassword) || request.NewPassword.Length < 10)
            return BadRequest(new ApiErrorResponse("AUTH_WEAK_PASSWORD", "La nueva contraseña debe tener al menos 10 caracteres."));

        var userId = User.GetUserId();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
            return NotFound();

        if (!passwordHasher.Verify(request.CurrentPassword, user.PasswordHash))
            return BadRequest(new ApiErrorResponse("AUTH_WRONG_CURRENT_PASSWORD", "La contraseña actual es incorrecta."));

        user.PasswordHash = passwordHasher.Hash(request.NewPassword);
        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(user.OrganizationId, user.Id, user.Username,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "auth.password.changed", nameof(User), user.Id.ToString(), true, ct: ct);

        return NoContent();
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<UserProfileDto>> Me(CancellationToken ct)
    {
        var profile = await authService.GetUserProfileAsync(User.GetUserId(), ct);
        return profile is null ? Unauthorized() : Ok(profile);
    }

    [HttpGet("sessions")]
    [Authorize]
    public async Task<ActionResult<IReadOnlyList<SessionDto>>> GetSessions(
        [FromHeader(Name = "X-Refresh-Token")] string? currentRefreshToken,
        CancellationToken ct)
    {
        var userId = User.GetUserId();
        var currentHash = string.IsNullOrWhiteSpace(currentRefreshToken)
            ? null
            : jwtService.HashToken(currentRefreshToken);

        var sessions = await db.UserSessions
            .AsNoTracking()
            .Where(s => s.UserId == userId && s.RevokedAtUtc == null && s.ExpiresAtUtc > DateTime.UtcNow)
            .OrderByDescending(s => s.CreatedAtUtc)
            .Select(s => new SessionDto(
                s.Id,
                s.IpAddress,
                s.UserAgent,
                s.CreatedAtUtc,
                s.ExpiresAtUtc,
                currentHash != null && s.RefreshTokenHash == currentHash))
            .ToListAsync(ct);

        return Ok(sessions);
    }

    [HttpDelete("sessions/{sessionId:guid}")]
    [Authorize]
    public async Task<IActionResult> RevokeSession(Guid sessionId, CancellationToken ct)
    {
        var userId = User.GetUserId();
        var session = await db.UserSessions.FirstOrDefaultAsync(s => s.Id == sessionId && s.UserId == userId, ct);
        if (session is null)
            return NotFound();

        session.RevokedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(User.GetOrganizationId(), userId, User.GetUsername(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "auth.session.revoked", nameof(UserSession), sessionId.ToString(), true, ct: ct);

        return NoContent();
    }

    [HttpPost("2fa/setup")]
    [Authorize]
    public async Task<ActionResult<TwoFactorSetupDto>> SetupTwoFactor(CancellationToken ct)
    {
        var userId = User.GetUserId();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null) return NotFound();

        var secret = twoFactorService.GenerateSecret();
        user.TwoFactorSecretEncrypted = secretProtector.Protect(secret);
        await db.SaveChangesAsync(ct);

        var uri = twoFactorService.BuildOtpAuthUri("Infrastructure Control Center", user.Email, secret);
        return Ok(new TwoFactorSetupDto(secret, uri));
    }

    [HttpPost("2fa/enable")]
    [Authorize]
    public async Task<IActionResult> EnableTwoFactor([FromBody] TwoFactorCodeRequest request, CancellationToken ct)
    {
        var userId = User.GetUserId();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null || string.IsNullOrEmpty(user.TwoFactorSecretEncrypted))
            return BadRequest(new ApiErrorResponse("AUTH_2FA_SETUP_REQUIRED", "Primero inicia la configuración de 2FA."));

        var secret = secretProtector.Unprotect(user.TwoFactorSecretEncrypted);
        if (!twoFactorService.VerifyCode(secret, request.Code))
            return BadRequest(new ApiErrorResponse("AUTH_INVALID_2FA_CODE", "Código TOTP inválido."));

        user.TwoFactorEnabled = true;
        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(user.OrganizationId, user.Id, user.Username,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "auth.2fa.enabled", nameof(User), user.Id.ToString(), true, ct: ct);

        return NoContent();
    }

    [HttpPost("2fa/disable")]
    [Authorize]
    public async Task<IActionResult> DisableTwoFactor([FromBody] TwoFactorCodeRequest request, CancellationToken ct)
    {
        var userId = User.GetUserId();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null || !user.TwoFactorEnabled || string.IsNullOrEmpty(user.TwoFactorSecretEncrypted))
            return BadRequest(new ApiErrorResponse("AUTH_2FA_NOT_ENABLED", "2FA no está habilitado."));

        var secret = secretProtector.Unprotect(user.TwoFactorSecretEncrypted);
        if (!twoFactorService.VerifyCode(secret, request.Code))
            return BadRequest(new ApiErrorResponse("AUTH_INVALID_2FA_CODE", "Código TOTP inválido."));

        user.TwoFactorEnabled = false;
        user.TwoFactorSecretEncrypted = null;
        await db.SaveChangesAsync(ct);

        await auditService.RecordAsync(user.OrganizationId, user.Id, user.Username,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            "auth.2fa.disabled", nameof(User), user.Id.ToString(), true, ct: ct);

        return NoContent();
    }

    private async Task<AuthResponse> IssueSessionAsync(User user, string? sourceIp, CancellationToken ct)
    {
        user.LastLoginAtUtc = DateTime.UtcNow;
        user.LastLoginIp = sourceIp;

        var rawRefresh = jwtService.GenerateOpaqueToken();
        db.UserSessions.Add(new UserSession
        {
            UserId = user.Id,
            RefreshTokenHash = jwtService.HashToken(rawRefresh),
            IpAddress = sourceIp,
            UserAgent = Request.Headers.UserAgent.ToString(),
            ExpiresAtUtc = DateTime.UtcNow.AddDays(_secOpts.RefreshTokenDays)
        });

        await db.SaveChangesAsync(ct);

        var profile = await authService.GetUserProfileAsync(user.Id, ct)
                      ?? throw new InvalidOperationException("No fue posible cargar el perfil de usuario.");

        var (accessToken, expiresAt) = jwtService.GenerateAccessToken(
            profile.Id, profile.OrganizationId, profile.Username, profile.Roles, profile.Permissions);

        return new AuthResponse(false, null, accessToken, rawRefresh, expiresAt, profile);
    }
}
