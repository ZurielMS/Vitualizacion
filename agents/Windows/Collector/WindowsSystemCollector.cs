using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.ServiceProcess;
using System.Text.Json;
using InfrastructureControlCenter.Agent.Shared.Inventory;
using Microsoft.Win32;

namespace InfrastructureControlCenter.Agent.Windows.Collector;

[SupportedOSPlatform("windows")]
public static class WindowsSystemCollector
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    public static (double? CpuPercent, double? RamPercent, double? DiskPercent, long? UptimeSeconds) CollectQuickMetrics()
    {
        double? ramPercent = null;
        var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (GlobalMemoryStatusEx(ref mem))
            ramPercent = mem.dwMemoryLoad;

        double? diskPercent = null;
        try
        {
            var sysDrive = DriveInfo.GetDrives().FirstOrDefault(d => d.IsReady && d.DriveType == DriveType.Fixed);
            if (sysDrive is not null && sysDrive.TotalSize > 0)
                diskPercent = Math.Round((1.0 - (double)sysDrive.AvailableFreeSpace / sysDrive.TotalSize) * 100.0, 2);
        }
        catch { }

        double? cpuPercent = null;
        try
        {
            var rawCpu = RunPowerShell("(Get-CimInstance Win32_Processor | Measure-Object -Property LoadPercentage -Average).Average");
            if (double.TryParse(rawCpu?.Trim(), out var parsedCpu))
                cpuPercent = Math.Round(parsedCpu, 2);
        }
        catch { }

        return (cpuPercent, ramPercent, diskPercent, Environment.TickCount64 / 1000);
    }

    public static AgentInventoryPayload CollectFullInventory(string agentId, string hostname)
    {
        var os = CollectOs();
        var cpuModel = Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", "Windows CPU")?.ToString()?.Trim();

        long? totalRamMb = null;
        var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (GlobalMemoryStatusEx(ref mem))
            totalRamMb = (long)(mem.ullTotalPhys / (1024 * 1024));

        var disks = DriveInfo.GetDrives()
            .Where(d => d.IsReady && d.DriveType == DriveType.Fixed)
            .Select(d => new AgentDiskPayload(d.Name, d.RootDirectory.FullName, d.DriveFormat, "Partition", d.TotalSize, d.TotalSize - d.AvailableFreeSpace))
            .ToList();

        var nics = CollectNics();
        var primaryIp = nics.FirstOrDefault(n => n.IsUp && !string.IsNullOrEmpty(n.IpAddress))?.IpAddress;
        var services = CollectServices();
        var packages = CollectInstalledPrograms();
        var (iisSites, iisPools) = CollectIis();
        var docker = CollectDockerContainers();

        var apps = new List<AgentApplicationPayload>();
        if (iisSites.Count > 0 || iisPools.Count > 0)
            apps.Add(new AgentApplicationPayload("IIS", null, "WebServer", "Running"));
        if (docker.Count > 0)
            apps.Add(new AgentApplicationPayload("Docker", null, "ContainerRuntime", "Running"));

        return new AgentInventoryPayload(
            agentId,
            hostname,
            primaryIp,
            cpuModel,
            Environment.ProcessorCount,
            Environment.ProcessorCount,
            totalRamMb,
            os,
            disks,
            nics,
            services,
            packages,
            apps,
            docker,
            iisSites,
            iisPools);
    }

    private static AgentOsPayload CollectOs()
    {
        var edition = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "ProductName", "Windows Server")?.ToString() ?? "Windows";
        var build = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuildNumber", "")?.ToString();
        var domain = Environment.UserDomainName;

        return new AgentOsPayload(
            "Windows",
            edition,
            Environment.OSVersion.Version.ToString(),
            build,
            RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant(),
            domain);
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

    private static IReadOnlyList<AgentServicePayload> CollectServices()
    {
        try
        {
            return ServiceController.GetServices()
                .Take(300)
                .Select(s => new AgentServicePayload(s.ServiceName, s.DisplayName, s.Status.ToString(), s.StartType.ToString()))
                .ToList();
        }
        catch
        {
            return [];
        }
    }

    private static IReadOnlyList<AgentPackagePayload> CollectInstalledPrograms()
    {
        var list = new List<AgentPackagePayload>();
        const string keyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        using var key = Registry.LocalMachine.OpenSubKey(keyPath);
        if (key is null) return list;

        foreach (var subName in key.GetSubKeyNames())
        {
            using var sub = key.OpenSubKey(subName);
            var name = sub?.GetValue("DisplayName")?.ToString();
            if (string.IsNullOrWhiteSpace(name)) continue;
            var ver = sub?.GetValue("DisplayVersion")?.ToString() ?? "";
            var pub = sub?.GetValue("Publisher")?.ToString();
            list.Add(new AgentPackagePayload(name, ver, pub));
            if (list.Count >= 400) break;
        }
        return list;
    }

    private static (IReadOnlyList<AgentIisSitePayload>, IReadOnlyList<AgentIisPoolPayload>) CollectIis()
    {
        var rawSites = RunPowerShell("if (Get-Module -ListAvailable WebAdministration) { Import-Module WebAdministration; Get-Website | Select-Object Name,State,PhysicalPath,applicationPool | ConvertTo-Json -Compress }");
        var rawPools = RunPowerShell("if (Get-Module -ListAvailable WebAdministration) { Import-Module WebAdministration; Get-ChildItem IIS:\\AppPools | Select-Object Name,State,managedRuntimeVersion | ConvertTo-Json -Compress }");

        var sites = new List<AgentIisSitePayload>();
        var pools = new List<AgentIisPoolPayload>();

        try
        {
            if (!string.IsNullOrWhiteSpace(rawSites))
            {
                using var doc = JsonDocument.Parse(rawSites);
                var elems = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement.EnumerateArray().ToArray() : [doc.RootElement];
                foreach (var el in elems)
                {
                    sites.Add(new AgentIisSitePayload(
                        el.GetProperty("Name").GetString() ?? "",
                        el.GetProperty("State").GetString() ?? "Unknown",
                        el.GetProperty("PhysicalPath").GetString() ?? "",
                        "[]",
                        el.TryGetProperty("applicationPool", out var ap) ? ap.GetString() : null,
                        null));
                }
            }

            if (!string.IsNullOrWhiteSpace(rawPools))
            {
                using var doc = JsonDocument.Parse(rawPools);
                var elems = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement.EnumerateArray().ToArray() : [doc.RootElement];
                foreach (var el in elems)
                {
                    pools.Add(new AgentIisPoolPayload(
                        el.GetProperty("Name").GetString() ?? "",
                        el.GetProperty("State").GetString() ?? "Unknown",
                        el.TryGetProperty("managedRuntimeVersion", out var rv) ? rv.GetString() : null));
                }
            }
        }
        catch { }

        return (sites, pools);
    }

    private static IReadOnlyList<AgentDockerPayload> CollectDockerContainers()
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "docker",
                Arguments = "ps -a --format {{.ID}}\\t{{.Names}}\\t{{.Image}}\\t{{.State}}",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            });
            if (proc is null) return [];
            var outStr = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(3000);
            if (proc.ExitCode != 0) return [];

            return outStr.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.Split('\t'))
                .Where(p => p.Length >= 4)
                .Select(p => new AgentDockerPayload(p[0], p[1], p[2], p[3], 0))
                .ToList();
        }
        catch
        {
            return [];
        }
    }

    private static string? RunPowerShell(string script)
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -NonInteractive -Command \"{script}\"",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            });
            if (proc is null) return null;
            var outStr = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(5000);
            return proc.ExitCode == 0 ? outStr : null;
        }
        catch
        {
            return null;
        }
    }
}
