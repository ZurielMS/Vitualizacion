using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text.Json;
using InfrastructureControlCenter.Domain.Connectors;

namespace InfrastructureControlCenter.Connectors.HyperV.Gateway;

[SupportedOSPlatform("windows")]
public static class HyperVLocalExecutor
{
    public static HyperVSyncPayload CollectSnapshot(string gatewayId)
    {
        var hostJson = RunPowerShell("""
            $cs = Get-CimInstance Win32_ComputerSystem
            $os = Get-CimInstance Win32_OperatingSystem
            $cpu = Get-CimInstance Win32_Processor | Select-Object -First 1
            [PSCustomObject]@{
              Hostname = $env:COMPUTERNAME
              Os = $os.Caption
              CpuCores = [int]$cpu.NumberOfLogicalProcessors
              MemoryMb = [long]([math]::Round($cs.TotalPhysicalMemory / 1MB))
            } | ConvertTo-Json -Compress
            """);

        var hostname = Environment.MachineName;
        var osName = "Windows Server Hyper-V";
        int? cores = Environment.ProcessorCount;
        long? ramMb = null;

        if (!string.IsNullOrWhiteSpace(hostJson))
        {
            using var doc = JsonDocument.Parse(hostJson);
            hostname = doc.RootElement.GetProperty("Hostname").GetString() ?? hostname;
            osName = doc.RootElement.GetProperty("Os").GetString() ?? osName;
            cores = doc.RootElement.GetProperty("CpuCores").GetInt32();
            ramMb = doc.RootElement.GetProperty("MemoryMb").GetInt64();
        }

        var vms = new List<VirtualMachineInfo>();
        var checkpoints = new Dictionary<string, IReadOnlyList<SnapshotInfo>>();
        var disks = new List<VirtualDiskInfo>();
        var switches = new List<VirtualNetworkInfo>();

        var vmsJson = RunPowerShell("""
            if (Get-Module -ListAvailable Hyper-V) {
              Import-Module Hyper-V
              Get-VM | ForEach-Object {
                $ip = ($_ | Get-VMNetworkAdapter | Select-Object -ExpandProperty IPAddresses -ErrorAction SilentlyContinue) | Where-Object { $_ -match '^\d+\.\d+\.\d+\.\d+$' } | Select-Object -First 1
                [PSCustomObject]@{
                  Id = $_.Id.ToString()
                  Name = $_.Name
                  State = $_.State.ToString()
                  Cpu = [int]$_.ProcessorCount
                  MemoryMb = [long]([math]::Round($_.MemoryAssigned / 1MB))
                  Ip = $ip
                }
              } | ConvertTo-Json -Compress
            }
            """);

        if (!string.IsNullOrWhiteSpace(vmsJson))
        {
            using var doc = JsonDocument.Parse(vmsJson);
            var arr = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement.EnumerateArray().ToArray() : [doc.RootElement];
            foreach (var el in arr)
            {
                var vmId = el.GetProperty("Id").GetString() ?? "";
                vms.Add(new VirtualMachineInfo(
                    vmId,
                    el.GetProperty("Name").GetString() ?? "",
                    el.GetProperty("State").GetString() ?? "Unknown",
                    el.GetProperty("Cpu").GetInt32(),
                    el.GetProperty("MemoryMb").GetInt64(),
                    "Hyper-V Guest",
                    el.TryGetProperty("Ip", out var ip) ? ip.GetString() : null,
                    null,
                    gatewayId));
            }
        }

        var swJson = RunPowerShell("""
            if (Get-Module -ListAvailable Hyper-V) {
              Import-Module Hyper-V
              Get-VMSwitch | ForEach-Object {
                [PSCustomObject]@{
                  Id = $_.Id.ToString()
                  Name = $_.Name
                  SwitchType = $_.SwitchType.ToString()
                }
              } | ConvertTo-Json -Compress
            }
            """);

        if (!string.IsNullOrWhiteSpace(swJson))
        {
            using var doc = JsonDocument.Parse(swJson);
            var arr = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement.EnumerateArray().ToArray() : [doc.RootElement];
            foreach (var el in arr)
            {
                switches.Add(new VirtualNetworkInfo(
                    el.GetProperty("Id").GetString() ?? "",
                    el.GetProperty("Name").GetString() ?? "",
                    "Hyper-V Virtual Switch",
                    null,
                    el.GetProperty("SwitchType").GetString()));
            }
        }

        var vhdJson = RunPowerShell("""
            if (Get-Module -ListAvailable Hyper-V) {
              Import-Module Hyper-V
              Get-VM | Get-VMHardDiskDrive | ForEach-Object {
                $vhd = Get-VHD -Path $_.Path -ErrorAction SilentlyContinue
                [PSCustomObject]@{
                  VmId = $_.VMId.ToString()
                  Path = $_.Path
                  Format = if ($vhd) { $vhd.VhdFormat.ToString() } else { "VHDX" }
                  SizeBytes = if ($vhd) { [long]$vhd.Size } else { 0 }
                }
              } | ConvertTo-Json -Compress
            }
            """);

        if (!string.IsNullOrWhiteSpace(vhdJson))
        {
            using var doc = JsonDocument.Parse(vhdJson);
            var arr = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement.EnumerateArray().ToArray() : [doc.RootElement];
            foreach (var el in arr)
            {
                var path = el.GetProperty("Path").GetString() ?? "";
                disks.Add(new VirtualDiskInfo(
                    path,
                    Path.GetFileName(path),
                    el.GetProperty("Format").GetString() ?? "VHDX",
                    el.GetProperty("SizeBytes").GetInt64(),
                    el.GetProperty("VmId").GetString(),
                    path));
            }
        }

        return new HyperVSyncPayload(
            gatewayId,
            new HostInfo(gatewayId, hostname, null, osName, cores, ramMb, "Online"),
            vms,
            disks,
            switches,
            checkpoints);
    }

    public static HyperVGatewayCommandResultRequest ExecuteCommand(HyperVGatewayCommandDto cmd)
    {
        try
        {
            var safeVmId = Guid.Parse(cmd.TargetVmId).ToString();
            string script = cmd.Action switch
            {
                "Start" => $"Import-Module Hyper-V; Get-VM -Id '{safeVmId}' | Start-VM",
                "Stop" => $"Import-Module Hyper-V; Get-VM -Id '{safeVmId}' | Stop-VM -Force",
                "Restart" => $"Import-Module Hyper-V; Get-VM -Id '{safeVmId}' | Restart-VM -Force",
                "Delete" => $"Import-Module Hyper-V; Get-VM -Id '{safeVmId}' | Remove-VM -Force",
                "Resize" => BuildResizeScript(safeVmId, cmd.PayloadJson),
                "CreateCheckpoint" => BuildCheckpointScript(safeVmId, cmd.PayloadJson),
                "RestoreCheckpoint" => BuildRestoreCheckpointScript(safeVmId, cmd.PayloadJson),
                "DeleteCheckpoint" => BuildDeleteCheckpointScript(safeVmId, cmd.PayloadJson),
                "CreateVm" => BuildCreateVmScript(cmd.PayloadJson),
                _ => throw new NotSupportedException($"Acción Hyper-V no soportada: {cmd.Action}")
            };

            var output = RunPowerShell(script, throwOnError: true);
            return new HyperVGatewayCommandResultRequest(true, output ?? $"Operación '{cmd.Action}' ejecutada correctamente en Hyper-V.");
        }
        catch (Exception ex)
        {
            return new HyperVGatewayCommandResultRequest(false, ex.Message);
        }
    }

    private static string BuildResizeScript(string vmId, string json)
    {
        using var doc = JsonDocument.Parse(json);
        var cpus = doc.RootElement.GetProperty("cpuCores").GetInt32();
        var memBytes = doc.RootElement.GetProperty("memoryMb").GetInt64() * 1024L * 1024L;
        return $"Import-Module Hyper-V; $vm = Get-VM -Id '{vmId}'; Set-VMProcessor -VM $vm -Count {cpus}; Set-VMMemory -VM $vm -StartupBytes {memBytes}";
    }

    private static string BuildCheckpointScript(string vmId, string json)
    {
        using var doc = JsonDocument.Parse(json);
        var name = SanitizeName(doc.RootElement.GetProperty("name").GetString() ?? $"Checkpoint-{DateTime.UtcNow:yyyyMMddHHmm}");
        return $"Import-Module Hyper-V; Get-VM -Id '{vmId}' | Checkpoint-VM -SnapshotName '{name}'";
    }

    private static string BuildRestoreCheckpointScript(string vmId, string json)
    {
        using var doc = JsonDocument.Parse(json);
        var snap = SanitizeName(doc.RootElement.GetProperty("snapshotName").GetString() ?? "");
        return $"Import-Module Hyper-V; Get-VMSnapshot -VMId '{vmId}' -Name '{snap}' | Restore-VMSnapshot -Confirm:$false";
    }

    private static string BuildDeleteCheckpointScript(string vmId, string json)
    {
        using var doc = JsonDocument.Parse(json);
        var snap = SanitizeName(doc.RootElement.GetProperty("snapshotName").GetString() ?? "");
        return $"Import-Module Hyper-V; Get-VMSnapshot -VMId '{vmId}' -Name '{snap}' | Remove-VMSnapshot -Confirm:$false";
    }

    private static string BuildCreateVmScript(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var name = SanitizeName(doc.RootElement.GetProperty("name").GetString() ?? "New-VM");
        var cpus = doc.RootElement.GetProperty("cpuCores").GetInt32();
        var memBytes = doc.RootElement.GetProperty("memoryMb").GetInt64() * 1024L * 1024L;
        var diskBytes = doc.RootElement.GetProperty("diskSizeGb").GetInt64() * 1024L * 1024L * 1024L;
        var sw = doc.RootElement.TryGetProperty("virtualNetworkName", out var s) ? SanitizeName(s.GetString() ?? "") : "";
        var swClause = string.IsNullOrEmpty(sw) ? "" : $" -SwitchName '{sw}'";
        return $"Import-Module Hyper-V; New-VM -Name '{name}' -Generation 2 -MemoryStartupBytes {memBytes} -NewVHDPath \"C:\\ProgramData\\Microsoft\\Windows\\Virtual Hard Disks\\{name}.vhdx\" -NewVHDSizeBytes {diskBytes}{swClause}; Set-VMProcessor -VMName '{name}' -Count {cpus}";
    }

    private static string SanitizeName(string input)
        => new(input.Where(c => char.IsLetterOrDigit(c) || c is '-' or '_' or ' ').ToArray());

    private static string? RunPowerShell(string script, bool throwOnError = false)
    {
        using var proc = Process.Start(new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoProfile -NonInteractive -Command \"{script.Replace("\"", "\\\"")}\"",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        }) ?? throw new InvalidOperationException("No se pudo iniciar powershell.exe.");

        var stdout = proc.StandardOutput.ReadToEnd();
        var stderr = proc.StandardError.ReadToEnd();
        proc.WaitForExit(30_000);

        if (proc.ExitCode != 0 && throwOnError)
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(stderr) ? $"ExitCode {proc.ExitCode}" : stderr.Trim());

        return proc.ExitCode == 0 ? stdout : null;
    }
}
