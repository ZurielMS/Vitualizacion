using Npgsql;

namespace InfrastructureControlCenter.Infrastructure.Persistence;

/// <summary>
/// Normalizes PostgreSQL connection strings so both ADO.NET key-value strings
/// and RFC-style URIs (postgres:// / postgresql:// from Neon, Render, Supabase, etc.) work seamlessly.
/// </summary>
public static class PostgresConnectionStringHelper
{
    public static string? Normalize(string? rawConnectionString)
    {
        if (string.IsNullOrWhiteSpace(rawConnectionString))
        {
            return rawConnectionString;
        }

        var trimmed = rawConnectionString.Trim().Trim('"', '\'');
        if (!trimmed.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) &&
            !trimmed.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
        {
            return trimmed;
        }

        var uri = new Uri(trimmed);
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : 5432,
            Database = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/'))
        };

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            var separatorIndex = uri.UserInfo.IndexOf(':');
            if (separatorIndex >= 0)
            {
                builder.Username = Uri.UnescapeDataString(uri.UserInfo[..separatorIndex]);
                builder.Password = Uri.UnescapeDataString(uri.UserInfo[(separatorIndex + 1)..]);
            }
            else
            {
                builder.Username = Uri.UnescapeDataString(uri.UserInfo);
            }
        }

        if (!string.IsNullOrWhiteSpace(uri.Query))
        {
            foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = pair.Split('=', 2);
                var key = Uri.UnescapeDataString(kv[0]).Trim().ToLowerInvariant();
                var value = kv.Length > 1 ? Uri.UnescapeDataString(kv[1]).Trim().ToLowerInvariant() : string.Empty;

                switch (key)
                {
                    case "sslmode":
                        builder.SslMode = value switch
                        {
                            "disable" => SslMode.Disable,
                            "allow" => SslMode.Allow,
                            "prefer" => SslMode.Prefer,
                            "require" => SslMode.Require,
                            "verify-ca" => SslMode.VerifyCA,
                            "verify-full" => SslMode.VerifyFull,
                            _ => SslMode.Require
                        };
                        break;
                    case "channel_binding":
                        builder.ChannelBinding = value switch
                        {
                            "disable" => ChannelBinding.Disable,
                            "prefer" => ChannelBinding.Prefer,
                            "require" => ChannelBinding.Require,
                            _ => ChannelBinding.Prefer
                        };
                        break;
                }
            }
        }

        return builder.ConnectionString;
    }
}
