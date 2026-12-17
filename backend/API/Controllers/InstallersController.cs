using System.Security.Cryptography;
using InfrastructureControlCenter.Application.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace InfrastructureControlCenter.API.Controllers;

[ApiController]
public sealed class InstallersController(IWebHostEnvironment env) : ControllerBase
{
    [HttpGet("/install/linux.sh")]
    [AllowAnonymous]
    public IActionResult GetLinuxInstaller()
    {
        var path = ResolveAgentFile("Linux", "Installer", "linux.sh");
        if (path is null)
            return NotFound(new ApiErrorResponse("INSTALLER_NOT_FOUND", "Instalador linux.sh no encontrado."));

        var content = System.IO.File.ReadAllText(path).Replace("\r\n", "\n");
        return Content(content, "text/x-shellscript; charset=utf-8");
    }

    [HttpGet("/install/windows.ps1")]
    [AllowAnonymous]
    public IActionResult GetWindowsPsInstaller()
    {
        var path = ResolveAgentFile("Windows", "Installer", "windows.ps1");
        if (path is null)
            return NotFound(new ApiErrorResponse("INSTALLER_NOT_FOUND", "Instalador windows.ps1 no encontrado."));

        return PhysicalFile(path, "text/plain; charset=utf-8", "windows.ps1");
    }

    [HttpGet("/install/InfrastructureControlAgent.msi")]
    [AllowAnonymous]
    public IActionResult GetWindowsMsiInstaller()
    {
        var path = ResolveAgentFile("Windows", "Installer", "InfrastructureControlAgent.msi");
        if (path is null)
        {
            return NotFound(new ApiErrorResponse(
                "MSI_NOT_BUILT",
                "El paquete InfrastructureControlAgent.msi aún no ha sido compilado con WiX Toolset en este servidor. Ejecuta scripts/build-agents.ps1 con WiX v4+ o utiliza windows.ps1."));
        }

        return PhysicalFile(path, "application/octet-stream", "InfrastructureControlAgent.msi");
    }

    [HttpGet("/api/v1/agents/binaries/{platform}/{arch}")]
    [AllowAnonymous]
    public IActionResult DownloadBinary(string platform, string arch)
    {
        var plat = platform.Trim().ToLowerInvariant();
        var ar = arch.Trim().ToLowerInvariant();

        var fileName = plat switch
        {
            "linux" => $"infracontrol-agent-linux-{ar}",
            "windows" => $"InfrastructureControlAgent-win-{ar}.exe",
            _ => null
        };

        if (fileName is null)
            return BadRequest(new ApiErrorResponse("INVALID_PLATFORM", "Plataforma inválida (linux | windows)."));

        var path = ResolveAgentDistFile(fileName);
        if (path is null)
        {
            return NotFound(new ApiErrorResponse(
                "AGENT_BINARY_NOT_PUBLISHED",
                $"El binario '{fileName}' no ha sido publicado aún. Ejecuta scripts/build-agents.ps1 o compila los proyectos en agents/."));
        }

        using var stream = System.IO.File.OpenRead(path);
        var sha256 = Convert.ToHexStringLower(SHA256.HashData(stream));
        Response.Headers["X-Checksum-Sha256"] = sha256;

        return PhysicalFile(path, "application/octet-stream", fileName);
    }

    private string? ResolveAgentFile(params string[] segments)
    {
        var candidates = new[]
        {
            Path.Combine(env.ContentRootPath, "agents", Path.Combine(segments)),
            Path.GetFullPath(Path.Combine(env.ContentRootPath, "..", "..", "agents", Path.Combine(segments))),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "agents", Path.Combine(segments)))
        };

        return candidates.FirstOrDefault(System.IO.File.Exists);
    }

    private string? ResolveAgentDistFile(string fileName)
    {
        var candidates = new[]
        {
            Path.Combine(env.ContentRootPath, "agents-dist", fileName),
            Path.GetFullPath(Path.Combine(env.ContentRootPath, "..", "..", "agents", "dist", fileName)),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "agents-dist", fileName))
        };

        return candidates.FirstOrDefault(System.IO.File.Exists);
    }
}
