<#
.SYNOPSIS
    Compila y publica los binarios de los agentes Linux (x64, arm64) y Windows (x64) en agents/dist/,
    y genera InfrastructureControlAgent.msi si WiX Toolset v4+ está instalado.
#>
$ErrorActionPreference = "Stop"
$Root = Resolve-Path (Join-Path $PSScriptRoot "..")
$DistDir = Join-Path $Root "agents\dist"
$NugetConfig = Join-Path $Root "backend\nuget.config"

New-Item -ItemType Directory -Force -Path $DistDir | Out-Null

Write-Host "Publicando agente Linux x64..." -ForegroundColor Cyan
dotnet publish (Join-Path $Root "agents\Linux\Service\LinuxAgent.csproj") `
    -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true `
    --configfile $NugetConfig -o (Join-Path $DistDir "tmp-linux-x64")
Copy-Item (Join-Path $DistDir "tmp-linux-x64\infracontrol-agent") (Join-Path $DistDir "infracontrol-agent-linux-x64") -Force
Remove-Item (Join-Path $DistDir "tmp-linux-x64") -Recurse -Force

Write-Host "Publicando agente Linux ARM64..." -ForegroundColor Cyan
dotnet publish (Join-Path $Root "agents\Linux\Service\LinuxAgent.csproj") `
    -c Release -r linux-arm64 --self-contained true -p:PublishSingleFile=true `
    --configfile $NugetConfig -o (Join-Path $DistDir "tmp-linux-arm64")
Copy-Item (Join-Path $DistDir "tmp-linux-arm64\infracontrol-agent") (Join-Path $DistDir "infracontrol-agent-linux-arm64") -Force
Remove-Item (Join-Path $DistDir "tmp-linux-arm64") -Recurse -Force

Write-Host "Publicando agente Windows x64..." -ForegroundColor Cyan
$WinPub = Join-Path $DistDir "tmp-win-x64"
dotnet publish (Join-Path $Root "agents\Windows\Service\WindowsAgent.csproj") `
    -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true `
    --configfile $NugetConfig -o $WinPub
Copy-Item (Join-Path $WinPub "InfrastructureControlAgent.exe") (Join-Path $DistDir "InfrastructureControlAgent-win-x64.exe") -Force

if (Get-Command wix -ErrorAction SilentlyContinue) {
    Write-Host "Compilando InfrastructureControlAgent.msi con WiX..." -ForegroundColor Cyan
    wix build (Join-Path $Root "agents\Windows\Installer\InfrastructureControlAgent.wxs") `
        -d "PublishDir=$WinPub" `
        -o (Join-Path $Root "agents\Windows\Installer\InfrastructureControlAgent.msi")
} else {
    Write-Warning "WiX CLI ('wix') no encontrado. Para generar el .msi instala WiX v4+: dotnet tool install --global wix"
}

Remove-Item $WinPub -Recurse -Force
Write-Host "Binarios publicados en $DistDir" -ForegroundColor Green
