namespace InfrastructureControlCenter.Modules.Workloads;

/// <summary>
/// Política estricta para el explorador de archivos remoto:
/// restringe raíces permitidas y bloquea rutas/archivos con credenciales o secretos.
/// </summary>
public static class FilePathSecurityPolicy
{
    private static readonly string[] AllowedPrefixes =
    [
        "/var/log",
        "/etc/nginx",
        "/opt",
        "/srv",
        "/var/www",
        @"C:\inetpub",
        @"C:\Logs",
        @"C:\ProgramData\InfrastructureControlAgent\logs"
    ];

    private static readonly string[] BlockedSegments =
    [
        "..",
        "/.ssh",
        "\\.ssh",
        "/etc/shadow",
        "/etc/gshadow",
        "/etc/sudoers",
        "credentials.json",
        ".env",
        "appsettings",
        "secrets",
        "private",
        "id_rsa",
        "id_ed25519",
        "SAM",
        "SECURITY",
        "NTDS.dit"
    ];

    private static readonly string[] BlockedExtensions =
    [
        ".pem", ".key", ".pfx", ".p12", ".kdbx", ".ppk", ".jks", ".crt"
    ];

    public static (bool Allowed, string Reason) ValidatePath(string? rawPath)
    {
        if (string.IsNullOrWhiteSpace(rawPath))
            return (false, "Ruta vacía.");

        var normalized = rawPath.Trim().Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
        var forwardNorm = rawPath.Trim().Replace('\\', '/');

        if (forwardNorm.Contains("..", StringComparison.Ordinal))
            return (false, "Traversal '..' bloqueado por seguridad.");

        foreach (var blocked in BlockedSegments)
        {
            if (forwardNorm.Contains(blocked.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase))
                return (false, $"Acceso bloqueado: ruta protegida ({blocked}).");
        }

        var ext = Path.GetExtension(forwardNorm);
        if (!string.IsNullOrEmpty(ext) && BlockedExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase))
            return (false, $"Tipo de archivo restringido por seguridad ({ext}).");

        var isWithinAllowedRoot = AllowedPrefixes.Any(prefix =>
        {
            var p = prefix.Replace('\\', '/').TrimEnd('/');
            return forwardNorm.Equals(p, StringComparison.OrdinalIgnoreCase) ||
                   forwardNorm.StartsWith(p + "/", StringComparison.OrdinalIgnoreCase);
        });

        return isWithinAllowedRoot
            ? (true, "Ruta autorizada.")
            : (false, "Ruta fuera de los directorios permitidos por la política (/var/log, /etc/nginx, /opt, /srv, /var/www, C:\\inetpub, C:\\Logs).");
    }

    public static IReadOnlyList<string> GetAllowedRoots() => AllowedPrefixes;
}
