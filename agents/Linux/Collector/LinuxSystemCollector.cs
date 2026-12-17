using System.Diagnostics;
using System.Globalization;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using InfrastructureControlCenter.Agent.Shared.Inventory;

namespace InfrastructureControlCenter.Agent.Linux.Collector;

public static class LinuxSystemCollector
{
    public static (double? CpuPercent, double? RamPercent, double? DiskPercent, long? UptimeSeconds) CollectQuickMetrics()
    {
        double? ramPercent = null;
        if (File.Exists("/proc/meminfo"))
        {
            var lines = File.ReadAllLines("/proc/meminfo");
            long totalKb = 0, availKb = 0;
            foreach (var line in lines)
            {
                if (line.StartsWith("MemTotal:")) totalKb = ParseProcKb(line);
                else if (line.StartsWith("MemAvailable:")) availKb = ParseProcKb(line);
            }
            if (totalKb > 0)
                ramPercent = Math.Round((1.0 - (double)availKb / totalKb) * 100.0, 2);
        }

        double? diskPercent = null;
        try
        {
            var rootDrive = DriveInfo.GetDrives().FirstOrDefault(d => d.IsReady && d.Name == "/");
            if (rootDrive is not null && rootDrive.TotalSize > 0)
                diskPercent = Math.Round((1.0 - (double)rootDrive.AvailableFreeSpace / rootDrive.TotalSize) * 100.0, 2);
        }
        catch { }

        double? cpuPercent = null;
        if (File.Exists("/proc/loadavg"))
        {
            var parts = File.ReadAllText("/proc/loadavg").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length > 0 && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var load1))
            {
                cpuPercent = Math.Round(Math.Min(100.0, (load1 / Math.Max(1, Environment.ProcessorCount)) * 100.0), 2);
            }
        }

        long? uptime = null;
        if (File.Exists("/proc/uptime"))
        {
            var parts = File.ReadAllText("/proc/uptime").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length > 0 && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var secs))
                uptime = (long)secs;
        }

        return (cpuPercent, ramPercent, diskPercent, uptime);
    }

    public static AgentInventoryPayload CollectFullInventory(string agentId, string hostname)
    {
        var os = CollectOs();
        var (cpuModel, cores) = CollectCpu();
        var totalRamMb = CollectTotalRamMb();
        var disks = CollectDisks();
        var nics = CollectNics();
        var primaryIp = nics.FirstOrDefault(n => n.IsUp && !string.IsNullOrEmpty(n.IpAddress))?.IpAddress;
        var services = CollectSystemdServices();
        var systemctlStatus = CollectSystemctlStatus();
        var packages = CollectPackages();
        var docker = CollectDockerContainers();

        var apps = new List<AgentApplicationPayload>();
        if (docker.Count > 0)
            apps.Add(new AgentApplicationPayload("Docker", null, "ContainerRuntime", "Running"));

        return new AgentInventoryPayload(
            agentId,
            hostname,
            primaryIp,
            cpuModel,
            cores,
            Environment.ProcessorCount,
            totalRamMb,
            os,
            disks,
            nics,
            services,
            packages,
            apps,
            docker,
            null,
            null,
            systemctlStatus);
    }

    private static AgentOsPayload CollectOs()
    {
        var distro = "Linux";
        var version = Environment.OSVersion.Version.ToString();
        if (File.Exists("/etc/os-release"))
        {
            foreach (var line in File.ReadAllLines("/etc/os-release"))
            {
                if (line.StartsWith("NAME=")) distro = line[5..].Trim('"');
                else if (line.StartsWith("VERSION_ID=")) version = line[11..].Trim('"');
            }
        }

        return new AgentOsPayload(
            "Linux",
            distro,
            version,
            RuntimeInformation.OSDescription,
            RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant(),
            null);
    }

    private static (string? Model, int Cores) CollectCpu()
    {
        string? model = null;
        if (File.Exists("/proc/cpuinfo"))
        {
            foreach (var line in File.ReadAllLines("/proc/cpuinfo"))
            {
                if (line.StartsWith("model name", StringComparison.OrdinalIgnoreCase))
                {
                    var idx = line.IndexOf(':');
                    if (idx > 0) { model = line[(idx + 1)..].Trim(); break; }
                }
            }
        }
        return (model ?? "Linux CPU", Environment.ProcessorCount);
    }

    private static long? CollectTotalRamMb()
    {
        if (!File.Exists("/proc/meminfo")) return null;
        foreach (var line in File.ReadAllLines("/proc/meminfo"))
        {
            if (line.StartsWith("MemTotal:"))
                return ParseProcKb(line) / 1024;
        }
        return null;
    }

    private static IReadOnlyList<AgentDiskPayload> CollectDisks()
    {
        var list = new List<AgentDiskPayload>();
        foreach (var d in DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType == DriveType.Fixed))
        {
            list.Add(new AgentDiskPayload(
                d.Name,
                d.RootDirectory.FullName,
                d.DriveFormat,
                "Partition",
                d.TotalSize,
                d.TotalSize - d.AvailableFreeSpace));
        }
        return list;
    }

    private static IReadOnlyList<AgentNicPayload> CollectNics()
    {
        var list = new List<AgentNicPayload>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.NetworkInterfaceType != NetworkInterfaceType.Loopback))
        {
            var props = nic.GetIPProperties();
            var ipv4 = props.UnicastAddresses.FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork);
            var gw = props.GatewayAddresses.FirstOrDefault(g => g.Address.AddressFamily == AddressFamily.InterNetwork);
            list.Add(new AgentNicPayload(
                nic.Name,
                ipv4?.Address.ToString(),
                ipv4?.IPv4Mask?.ToString(),
                gw?.Address.ToString(),
                nic.GetPhysicalAddress().ToString(),
                nic.Speed > 0 ? nic.Speed / 1_000_000 : null,
                nic.OperationalStatus == OperationalStatus.Up));
        }
        return list;
    }

    private static IReadOnlyList<AgentServicePayload> CollectSystemdServices()
    {
        var output = RunShell("systemctl", "list-units --type=service --all --no-pager --no-legend --plain");
        if (string.IsNullOrWhiteSpace(output)) return [];

        var list = new List<AgentServicePayload>();
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var cols = line.Split(' ', 5, StringSplitOptions.RemoveEmptyEntries);
            if (cols.Length < 4) continue;
            var description = cols.Length >= 5 ? cols[4].Trim() : cols[0];
            list.Add(new AgentServicePayload(cols[0], description, cols[3], cols[1]));
            if (list.Count >= 200) break;
        }
        return list;
    }

    private static string? CollectSystemctlStatus()
    {
        var output = RunShell("systemctl", "status --no-pager --full", allowNonZeroExit: true);
        if (string.IsNullOrWhiteSpace(output)) return null;

        const int maxLength = 60_000;
        return output.Length > maxLength ? output[..maxLength] + "\n... [salida truncada a 60 KB]" : output.TrimEnd();
    }

    private static IReadOnlyList<AgentPackagePayload> CollectPackages()
    {
        var dpkg = RunShell("dpkg-query", "-W -f=${Package}\\t${Version}\\n");
        var mgr = "dpkg";
        if (string.IsNullOrWhiteSpace(dpkg))
        {
            dpkg = RunShell("rpm", "-qa --qf %{NAME}\\t%{VERSION}-%{RELEASE}\\n");
            mgr = "rpm";
        }
        if (string.IsNullOrWhiteSpace(dpkg)) return [];

        var list = new List<AgentPackagePayload>();
        foreach (var line in dpkg.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split('\t');
            if (parts.Length >= 2)
                list.Add(new AgentPackagePayload(parts[0], parts[1], mgr));
            if (list.Count >= 500) break;
        }
        return list;
    }

    private static IReadOnlyList<AgentDockerPayload> CollectDockerContainers()
    {
        var ps = RunShell("docker", "ps -a --format {{.ID}}\\t{{.Names}}\\t{{.Image}}\\t{{.State}}");
        if (string.IsNullOrWhiteSpace(ps)) return [];

        var list = new List<AgentDockerPayload>();
        foreach (var line in ps.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split('\t');
            if (parts.Length >= 4)
                list.Add(new AgentDockerPayload(parts[0], parts[1], parts[2], parts[3], 0));
        }
        return list;
    }

    private static long ParseProcKb(string line)
    {
        var digits = new string(line.Where(char.IsDigit).ToArray());
        return long.TryParse(digits, out var kb) ? kb : 0;
    }

    private static string? RunShell(string fileName, string args, bool allowNonZeroExit = false)
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = args,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            });
            if (proc is null) return null;
            var output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(4000);
            return (allowNonZeroExit || proc.ExitCode == 0) ? output : null;
        }
        catch
        {
            return null;
        }
    }
}
