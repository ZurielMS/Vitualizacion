<#
.SYNOPSIS
    Instalador automático del agente Windows para Infrastructure Control Center.
    Compatible con Windows Server 2016, 2019, 2022 y 2025.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Server,
    [Parameter(Mandatory = $true)][string]$Token,
    [string]$Name = $env:COMPUTERNAME,
    [string]$Group = "DEFAULT",
    [int]$Interval = 60
)

$ErrorActionPreference = "Stop"

# Verificar privilegios de Administrador
$currentPrincipal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $currentPrincipal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw "Este instalador debe ejecutarse en PowerShell como Administrador."
}

$ServerUrl = $Server.Trim().TrimEnd('/')
if ($ServerUrl -notmatch '^https?://') {
    $ServerUrl = "http://$ServerUrl"
}
$ServiceName = "InfrastructureControlAgent"
$InstallDir = Join-Path $env:ProgramFiles "InfrastructureControlAgent"
$ExePath = Join-Path $InstallDir "InfrastructureControlAgent.exe"
$DataDir = Join-Path $env:ProgramData "InfrastructureControlAgent"
$ConfigPath = Join-Path $DataDir "credentials.json"

$Arch = if ([System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture -eq [System.Runtime.InteropServices.Architecture]::Arm64) { "arm64" } else { "x64" }

Write-Host "[1/7] Verificando conectividad con $ServerUrl..." -ForegroundColor Cyan
$health = Invoke-RestMethod -Uri "$ServerUrl/health" -TimeoutSec 20
if ($health -is [string] -and $health -match '<!doctype|<html') {
    throw "La URL '$ServerUrl' devolvió HTML (probablemente la URL del Frontend SPA) en lugar del Backend API."
}
if (-not $health.status) {
    throw "Respuesta inválida desde '$ServerUrl/health'. Verifica que sea la URL del Backend de InfraControl."
}
if ($health.status -ne "Healthy") {
    Write-Warning "El servidor respondió estado: $($health.status)"
}

Write-Host "[2/7] Preparando directorios de instalación..." -ForegroundColor Cyan
New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null
New-Item -ItemType Directory -Force -Path $DataDir | Out-Null

$existingSvc = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
if ($existingSvc -and $existingSvc.Status -eq 'Running') {
    Write-Host "Deteniendo servicio existente..."
    Stop-Service -Name $ServiceName -Force
}

Write-Host "[3/7] Descargando binario para Windows ($Arch)..." -ForegroundColor Cyan
$TempExe = Join-Path $env:TEMP "InfrastructureControlAgent-$Arch.exe"
$Response = Invoke-WebRequest -Uri "$ServerUrl/api/v1/agents/binaries/windows/$Arch" -OutFile $TempExe -PassThru

Write-Host "[4/7] Validando integridad SHA-256..." -ForegroundColor Cyan
$ExpectedHash = $Response.Headers["X-Checksum-Sha256"]
if ($ExpectedHash) {
    $ActualHash = (Get-FileHash -Path $TempExe -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($ActualHash -ne $ExpectedHash.ToLowerInvariant()) {
        throw "Falló la validación SHA-256 del binario."
    }
}

Move-Item -Path $TempExe -Destination $ExePath -Force

Write-Host "[5/7] Registrando servidor y enviando inventario inicial..." -ForegroundColor Cyan
& $ExePath enroll --server $ServerUrl --token $Token --name $Name --group $Group --interval $Interval --config $ConfigPath
if ($LASTEXITCODE -ne 0) {
    throw "Falló el registro del agente contra $ServerUrl"
}

Write-Host "[6/7] Configurando servicio Windows '$ServiceName'..." -ForegroundColor Cyan
if (-not $existingSvc) {
    New-Service -Name $ServiceName `
        -BinaryPathName "`"$ExePath`" --config `"$ConfigPath`"" `
        -DisplayName "Infrastructure Control Center Agent" `
        -Description "Agente oficial de monitoreo e inventario 24/7 para Infrastructure Control Center." `
        -StartupType Automatic | Out-Null
}

sc.exe failure $ServiceName reset= 86400 actions= restart/10000/restart/30000/restart/60000 | Out-Null

Write-Host "[7/7] Iniciando servicio '$ServiceName'..." -ForegroundColor Cyan
Start-Service -Name $ServiceName
Get-Service -Name $ServiceName
Write-Host "Agente instalado y monitoreando correctamente." -ForegroundColor Green
