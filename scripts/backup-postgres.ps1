<#
.SYNOPSIS
    Genera un respaldo comprimido y verificado con SHA-256 de la base de datos PostgreSQL de InfraControl.
#>
[CmdletBinding()]
param(
    [string]$ContainerName = "icc-postgres",
    [string]$Database = "infracontrol",
    [string]$Username = "icc_admin",
    [string]$OutputDir = "$PSScriptRoot\..\database\backups",
    [int]$KeepLast = 14
)

$ErrorActionPreference = "Stop"
New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null

$stamp = (Get-Date).ToUniversalTime().ToString("yyyyMMdd-HHmmss")
$sqlFile = Join-Path $OutputDir "infracontrol-$stamp.sql"
$gzFile = "$sqlFile.gz"
$shaFile = "$gzFile.sha256"

Write-Host "[1/3] Ejecutando pg_dump dentro de '$ContainerName'..." -ForegroundColor Cyan
docker exec $ContainerName pg_dump -U $Username -d $Database --clean --if-exists --no-owner --no-privileges | Out-File -FilePath $sqlFile -Encoding utf8
if ($LASTEXITCODE -ne 0) {
    throw "Falló pg_dump sobre '$ContainerName'."
}

Write-Host "[2/3] Comprimiendo respaldo y calculando SHA-256..." -ForegroundColor Cyan
$inStream = [System.IO.File]::OpenRead($sqlFile)
$outStream = [System.IO.File]::Create($gzFile)
$gzip = New-Object System.IO.Compression.GzipStream($outStream, [System.IO.Compression.CompressionLevel]::Optimal)
try {
    $inStream.CopyTo($gzip)
} finally {
    $gzip.Dispose()
    $outStream.Dispose()
    $inStream.Dispose()
}
Remove-Item $sqlFile -Force

$hash = (Get-FileHash -Path $gzFile -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  $(Split-Path $gzFile -Leaf)" | Out-File -FilePath $shaFile -Encoding ascii

Write-Host "[3/3] Aplicando retención (últimos $KeepLast respaldos)..." -ForegroundColor Cyan
Get-ChildItem -Path $OutputDir -Filter "infracontrol-*.sql.gz" |
    Sort-Object LastWriteTimeUtc -Descending |
    Select-Object -Skip $KeepLast |
    ForEach-Object {
        Remove-Item $_.FullName -Force -ErrorAction SilentlyContinue
        Remove-Item "$($_.FullName).sha256" -Force -ErrorAction SilentlyContinue
    }

Write-Host "Respaldo completado: $gzFile" -ForegroundColor Green
Write-Host "SHA-256: $hash" -ForegroundColor Gray
