using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using InfrastructureControlCenter.Application.Common;
using InfrastructureControlCenter.Application.DTOs.Admin;
using InfrastructureControlCenter.Application.DTOs.Auth;
using InfrastructureControlCenter.Domain.Enums;
using InfrastructureControlCenter.Domain.Security;
using OtpNet;
using Xunit;

namespace InfrastructureControlCenter.Tests;

public sealed class AuthAndRbacIntegrationTests
{
    private static async Task<AuthResponse> LoginAsSuperAdminAsync(HttpClient client)
    {
        var res = await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("superadmin", "Admin#ChangeMe2026!"));
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<AuthResponse>())!;
    }

    [Fact]
    public async Task HealthAndSeededLogin_ShouldWorkAndRecordAudit()
    {
        using var factory = new TestWebAppFactory();
        using var client = factory.CreateClient();

        var health = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);

        var auth = await LoginAsSuperAdminAsync(client);
        Assert.False(auth.RequiresTwoFactor);
        Assert.NotNull(auth.AccessToken);
        Assert.NotNull(auth.RefreshToken);
        Assert.Contains("Superadministrador", auth.User!.Roles);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        var meRes = await client.GetAsync("/api/v1/auth/me");
        meRes.EnsureSuccessStatusCode();
        var me = await meRes.Content.ReadFromJsonAsync<UserProfileDto>();
        Assert.Equal("superadmin", me!.Username);

        var auditRes = await client.GetAsync("/api/v1/audit?action=auth.login.succeeded");
        auditRes.EnsureSuccessStatusCode();
        var auditPage = await auditRes.Content.ReadFromJsonAsync<PagedResult<AuditLogDto>>();
        Assert.NotEmpty(auditPage!.Items);
    }

    [Fact]
    public async Task RbacAndResourceScopes_ShouldEnforcePermissionsOnBackend()
    {
        using var factory = new TestWebAppFactory();
        using var client = factory.CreateClient();

        var adminAuth = await LoginAsSuperAdminAsync(client);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminAuth.AccessToken);

        // Fetch roles to find Auditor role
        var roles = await client.GetFromJsonAsync<List<RoleDetailDto>>("/api/v1/roles");
        var auditorRole = roles!.Single(r => r.Code == SystemRoleCodes.Auditor);

        // Create second project
        var createProjRes = await client.PostAsJsonAsync("/api/v1/infrastructure/projects",
            new CreateProjectRequest("Proyecto Finanzas", "FIN", "Finanzas", "Proyecto aislado"));
        createProjRes.EnsureSuccessStatusCode();
        var finProject = (await createProjRes.Content.ReadFromJsonAsync<ProjectDto>())!;

        // Create Auditor user
        var createUserRes = await client.PostAsJsonAsync("/api/v1/users",
            new CreateUserRequest("auditor.demo", "auditor@icc.local", "Auditor Demo", "Auditoría",
                "AuditorPass#2026!", true, [auditorRole.Id]));
        createUserRes.EnsureSuccessStatusCode();
        var auditorUser = (await createUserRes.Content.ReadFromJsonAsync<UserListItemDto>())!;

        // Restrict Auditor to ONLY finProject via ResourceScope
        var scopeRes = await client.PostAsJsonAsync($"/api/v1/users/{auditorUser.Id}/scopes",
            new AssignResourceScopeRequest(ResourceScopeType.Project, finProject.Id, finProject.Code, null, ScopeAccessEffect.Allow));
        scopeRes.EnsureSuccessStatusCode();

        // Login as Auditor
        using var auditorClient = factory.CreateClient();
        var auditorLogin = await auditorClient.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("auditor.demo", "AuditorPass#2026!"));
        auditorLogin.EnsureSuccessStatusCode();
        var auditorAuth = (await auditorLogin.Content.ReadFromJsonAsync<AuthResponse>())!;
        auditorClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auditorAuth.AccessToken);

        // Auditor MUST get 403 Forbidden on users.manage endpoint
        var forbiddenRes = await auditorClient.GetAsync("/api/v1/users");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenRes.StatusCode);

        // Auditor MUST see audit logs
        var auditOk = await auditorClient.GetAsync("/api/v1/audit");
        Assert.Equal(HttpStatusCode.OK, auditOk.StatusCode);

        // Auditor MUST see ONLY the scoped project (FIN), not CORE
        var visibleProjects = await auditorClient.GetFromJsonAsync<List<ProjectDto>>("/api/v1/infrastructure/projects");
        Assert.Single(visibleProjects!);
        Assert.Equal("FIN", visibleProjects![0].Code);
    }

    [Fact]
    public async Task TwoFactorAndRefreshTokenRotation_ShouldWorkEndToEnd()
    {
        using var factory = new TestWebAppFactory();
        using var client = factory.CreateClient();

        var auth = await LoginAsSuperAdminAsync(client);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        // Refresh token rotation
        var refreshRes = await client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshTokenRequest(auth.RefreshToken!));
        refreshRes.EnsureSuccessStatusCode();
        var refreshed = (await refreshRes.Content.ReadFromJsonAsync<AuthResponse>())!;
        Assert.NotEqual(auth.RefreshToken, refreshed.RefreshToken);

        // Old refresh token must be rejected
        var replayRes = await client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshTokenRequest(auth.RefreshToken!));
        Assert.Equal(HttpStatusCode.Unauthorized, replayRes.StatusCode);

        // Setup and enable 2FA
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", refreshed.AccessToken);
        var setup = await client.PostAsync("/api/v1/auth/2fa/setup", null);
        setup.EnsureSuccessStatusCode();
        var setupDto = (await setup.Content.ReadFromJsonAsync<TwoFactorSetupDto>())!;

        var totp = new Totp(Base32Encoding.ToBytes(setupDto.SecretKey));
        var enableRes = await client.PostAsJsonAsync("/api/v1/auth/2fa/enable", new TwoFactorCodeRequest(totp.ComputeTotp()));
        enableRes.EnsureSuccessStatusCode();

        // Next login must require 2FA
        using var freshClient = factory.CreateClient();
        var challengeRes = await freshClient.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("superadmin", "Admin#ChangeMe2026!"));
        challengeRes.EnsureSuccessStatusCode();
        var challenge = (await challengeRes.Content.ReadFromJsonAsync<AuthResponse>())!;
        Assert.True(challenge.RequiresTwoFactor);
        Assert.NotNull(challenge.TwoFactorToken);

        var verifyRes = await freshClient.PostAsJsonAsync("/api/v1/auth/verify-2fa",
            new VerifyTwoFactorRequest(challenge.TwoFactorToken!, totp.ComputeTotp()));
        verifyRes.EnsureSuccessStatusCode();
        var completed = (await verifyRes.Content.ReadFromJsonAsync<AuthResponse>())!;
        Assert.NotNull(completed.AccessToken);
    }
}
