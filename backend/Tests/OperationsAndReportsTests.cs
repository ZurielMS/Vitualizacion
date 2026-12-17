using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using InfrastructureControlCenter.Application.DTOs.Admin;
using InfrastructureControlCenter.Application.DTOs.Auth;
using InfrastructureControlCenter.Application.DTOs.Operations;
using InfrastructureControlCenter.Domain.Security;
using InfrastructureControlCenter.Infrastructure.Persistence;
using InfrastructureControlCenter.Modules.Operations;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace InfrastructureControlCenter.Tests;

public sealed class OperationsAndReportsTests
{
    [Fact]
    public async Task Operations_ShouldEnforceAllowlistIdempotencyDualApprovalAndWorkerExecution()
    {
        using var factory = new TestWebAppFactory();
        using var admin1 = factory.CreateClient();

        var login1 = await admin1.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("superadmin", "Admin#ChangeMe2026!"));
        var auth1 = (await login1.Content.ReadFromJsonAsync<AuthResponse>())!;
        admin1.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth1.AccessToken);

        // Create second SuperAdmin user for dual-approval verification
        var roles = await admin1.GetFromJsonAsync<List<RoleDetailDto>>("/api/v1/roles");
        var superRole = roles!.Single(r => r.Code == SystemRoleCodes.SuperAdmin);
        var create2 = await admin1.PostAsJsonAsync("/api/v1/users",
            new CreateUserRequest("secadmin2", "secadmin2@icc.local", "Segundo Admin", "Seguridad",
                "SecondAdmin#2026!", true, [superRole.Id]));
        create2.EnsureSuccessStatusCode();

        // 1. Disallowed arbitrary shell command rejected
        var badOp = await admin1.PostAsJsonAsync("/api/v1/operations",
            new CreateOperationRequest("bash.exec", "Host", null, "{\"cmd\":\"rm -rf /\"}", null));
        Assert.Equal(HttpStatusCode.BadRequest, badOp.StatusCode);

        // 2. Enqueue operation requiring dual approval with explicit IdempotencyKey
        var idemKey = $"health-{Guid.NewGuid():N}";
        var opRes = await admin1.PostAsJsonAsync("/api/v1/operations",
            new CreateOperationRequest("system.healthcheck", "Platform", null, "{}", idemKey, RequiresApproval: true));
        Assert.Equal(HttpStatusCode.Accepted, opRes.StatusCode);
        var op = (await opRes.Content.ReadFromJsonAsync<OperationItemDto>())!;
        Assert.Equal("PendingApproval", op.Status);

        // 3. Duplicate IdempotencyKey MUST return 409 Conflict
        var dupRes = await admin1.PostAsJsonAsync("/api/v1/operations",
            new CreateOperationRequest("system.healthcheck", "Platform", null, "{}", idemKey, RequiresApproval: true));
        Assert.Equal(HttpStatusCode.Conflict, dupRes.StatusCode);

        // 4. Same requester CANNOT self-approve (Dual control)
        var selfApprove = await admin1.PostAsJsonAsync($"/api/v1/operations/{op.Id}/approve", new ApprovalDecisionRequest("self"));
        Assert.Equal(HttpStatusCode.BadRequest, selfApprove.StatusCode);

        // 5. Second admin approves -> Worker executes
        using var admin2 = factory.CreateClient();
        var login2 = await admin2.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("secadmin2", "SecondAdmin#2026!"));
        var auth2 = (await login2.Content.ReadFromJsonAsync<AuthResponse>())!;
        admin2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth2.AccessToken);

        var approveRes = await admin2.PostAsJsonAsync($"/api/v1/operations/{op.Id}/approve", new ApprovalDecisionRequest("Aprobado por par"));
        approveRes.EnsureSuccessStatusCode();

        // Execute synchronously via OperationExecutionService to assert deterministic completion
        using (var scope = factory.Services.CreateScope())
        {
            var exec = scope.ServiceProvider.GetRequiredService<OperationExecutionService>();
            await exec.ExecuteByIdAsync(op.Id);

            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var updated = await db.Operations.FindAsync(op.Id);
            Assert.Equal(Domain.Enums.OperationStatus.Succeeded, updated!.Status);
        }
    }

    [Fact]
    public async Task Reports_ShouldGenerateRealCsvExcelAndPdfFiles()
    {
        using var factory = new TestWebAppFactory();
        using var client = factory.CreateClient();

        var login = await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("superadmin", "Admin#ChangeMe2026!"));
        var auth = (await login.Content.ReadFromJsonAsync<AuthResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        var preview = await client.GetFromJsonAsync<ReportPreviewResponse>("/api/v1/reports/preview?type=audit");
        Assert.NotNull(preview);
        Assert.NotEmpty(preview!.Rows);

        var csvRes = await client.GetAsync("/api/v1/reports/export?type=audit&format=csv");
        csvRes.EnsureSuccessStatusCode();
        var csvText = await csvRes.Content.ReadAsStringAsync();
        Assert.Contains("Fecha UTC,Usuario,Accion", csvText);

        var xlsxRes = await client.GetAsync("/api/v1/reports/export?type=audit&format=xlsx");
        xlsxRes.EnsureSuccessStatusCode();
        var xlsxBytes = await xlsxRes.Content.ReadAsByteArrayAsync();
        Assert.True(xlsxBytes.Length > 100);
        Assert.Equal((byte)'P', xlsxBytes[0]);
        Assert.Equal((byte)'K', xlsxBytes[1]); // OpenXML ZIP signature

        var pdfRes = await client.GetAsync("/api/v1/reports/export?type=audit&format=pdf");
        pdfRes.EnsureSuccessStatusCode();
        var pdfBytes = await pdfRes.Content.ReadAsByteArrayAsync();
        var pdfStr = Encoding.ASCII.GetString(pdfBytes);
        Assert.StartsWith("%PDF-1.4", pdfStr);
        Assert.Contains("%%EOF", pdfStr);
    }
}
