<#
.SYNOPSIS
    Prueba de carga concurrente y latencia (p50/p95/throughput) sobre Infrastructure Control Center.
#>
[CmdletBinding()]
param(
    [string]$BaseUrl = "http://localhost",
    [string]$Identifier = "superadmin",
    [string]$Password = "Admin#ChangeMe2026!",
    [int]$Requests = 60,
    [int]$Concurrency = 10
)

$ErrorActionPreference = "Stop"
$BaseUrl = $BaseUrl.TrimEnd('/')

Write-Host "Autenticando contra $BaseUrl..." -ForegroundColor Cyan
$loginBody = @{ identifier = $Identifier; password = $Password } | ConvertTo-Json
$auth = Invoke-RestMethod -Uri "$BaseUrl/api/v1/auth/login" -Method Post -ContentType "application/json" -Body $loginBody
$token = $auth.accessToken

$endpoints = @(
    "/health",
    "/metrics",
    "/api/v1/monitoring/dashboard/summary",
    "/api/v1/hosts",
    "/api/v1/alerts"
)

Write-Host "Ejecutando $Requests peticiones ($Concurrency en paralelo)..." -ForegroundColor Cyan
$swTotal = [System.Diagnostics.Stopwatch]::StartNew()
$results = [System.Collections.Concurrent.ConcurrentBag[psobject]]::new()

$batches = [Math]::Ceiling($Requests / $Concurrency)
for ($b = 0; $b -lt $batches; $b++) {
    $jobs = @()
    for ($c = 0; $c -lt $Concurrency -and (($b * $Concurrency + $c) -lt $Requests); $c++) {
        $idx = $b * $Concurrency + $c
        $path = $endpoints[$idx % $endpoints.Count]
        $url = "$BaseUrl$path"
        $jobs += Start-Job -ScriptBlock {
            param($u, $tok)
            $sw = [System.Diagnostics.Stopwatch]::StartNew()
            try {
                $r = Invoke-WebRequest -Uri $u -Headers @{ Authorization = "Bearer $tok" } -UseBasicParsing -TimeoutSec 10
                $sw.Stop()
                [pscustomobject]@{ Path = $u; Status = [int]$r.StatusCode; Ms = $sw.ElapsedMilliseconds; Ok = $true }
            } catch {
                $sw.Stop()
                [pscustomobject]@{ Path = $u; Status = 0; Ms = $sw.ElapsedMilliseconds; Ok = $false }
            }
        } -ArgumentList $url, $token
    }
    $done = $jobs | Wait-Job | Receive-Job
    $jobs | Remove-Job -Force
    foreach ($item in $done) { $results.Add($item) }
}
$swTotal.Stop()

$arr = $results.ToArray()
$okCount = ($arr | Where-Object { $_.Ok }).Count
$failCount = $arr.Count - $okCount
$sortedMs = ($arr | Sort-Object Ms | Select-Object -ExpandProperty Ms)
$p50 = $sortedMs[[int][Math]::Floor($sortedMs.Count * 0.50)]
$p95 = $sortedMs[[int][Math]::Min($sortedMs.Count - 1, [Math]::Floor($sortedMs.Count * 0.95))]
$rps = [Math]::Round($arr.Count / [Math]::Max(0.1, $swTotal.Elapsed.TotalSeconds), 2)

Write-Host ""
Write-Host "=== RESULTADOS PRUEBA DE CARGA ===" -ForegroundColor Green
Write-Host "Total: $($arr.Count) | Exitosas: $okCount | Fallidas: $failCount"
Write-Host "Duración total: $([Math]::Round($swTotal.Elapsed.TotalSeconds, 2)) s | Throughput: $rps req/s"
Write-Host "Latencia p50: $p50 ms | p95: $p95 ms"
if ($failCount -gt 0) { throw "Se detectaron $failCount peticiones fallidas." }
