<#
.SYNOPSIS
    Restaura un respaldo .sql.gz verificando previamente su checksum SHA-256.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$BackupFile,
    [string]$ContainerName = "icc-postgres",
    [string]$Database = "infracontrol",
    [string]$Username = "icc_admin"
)

$ErrorActionPreference = "Stop"
if (-not (Test-Path $BackupFile)) {
    throw "No existe el archivo de respaldo: $BackupFile"
}

$shaFile = "$BackupFile.sha256"
if (Test-Path $shaFile) {
    $expected = ((Get-Content $shaFile -Raw).Trim() -split '\s+')[0].ToLowerInvariant()
    $actual = (Get-FileHash -Path $BackupFile -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($expected -ne $actual) {
        throw "Falló la validación SHA-256 (esperado: $expected, actual: $actual). Restauración abortada."
    }
    Write-Host "Checksum SHA-256 verificado correctamente." -ForegroundColor Green
} else {
    Write-Warning "No se encontró archivo .sha256; continuando sin verificación previa."
}

$tempSql = Join-Path $env:TEMP "icc-restore-$([Guid]::NewGuid().ToString('N')).sql"
try {
    $inStream = [System.IO.File]::OpenRead($BackupFile)
    $gzip = New-Object System.IO.Compression.GzipStream($inStream, [System.IO.Compression.CompressionMode]::Decompress)
    $outStream = [System.IO.File]::Create($tempSql)
    try {
        $gzip.CopyTo($outStream)
    } finally {
        $outStream.Dispose()
        $gzip.Dispose()
        $inStream.Dispose()
    }

    Write-Host "Restaurando en PostgreSQL ($ContainerName / $Database)..." -ForegroundColor Cyan
    Get-Content $tempSql -Raw | docker exec -i $ContainerName psql -v ON_ERROR_STOP=1 -U $Username -d $Database
    if ($LASTEXITCODE -ne 0) {
        throw "psql devolvió error durante la restauración."
    }
    Write-Host "Base de datos restaurada con éxito." -ForegroundColor Green
} finally {
    Remove-Item $tempSql -Force -ErrorAction SilentlyContinue
}
