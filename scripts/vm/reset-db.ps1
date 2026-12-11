# Riporta il database di test allo stato di partenza (backup "baseline") e applica il seed opzionale.
# Collaudo - eseguito dentro la VM all'inizio di ogni sessione, se il profilo ha un database.
param(
    [string]$Server     = "localhost\SQLEXPRESS",
    [string]$Database   = "MiaAppTest",
    [string]$Backup     = "C:\Collaudo\config\db\baseline.bak",
    [string]$SeedScript = ""
)
$ErrorActionPreference = "Stop"

if (-not (Test-Path $Backup)) { throw "Backup baseline non trovato: $Backup" }

$sql = @"
IF DB_ID(N'$Database') IS NOT NULL
    ALTER DATABASE [$Database] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
RESTORE DATABASE [$Database] FROM DISK = N'$Backup' WITH REPLACE;
ALTER DATABASE [$Database] SET MULTI_USER;
"@

& sqlcmd -S $Server -E -b -Q $sql
if ($LASTEXITCODE -ne 0) { throw "Ripristino del database fallito (sqlcmd exit $LASTEXITCODE)" }

if ($SeedScript -and (Test-Path $SeedScript)) {
    & sqlcmd -S $Server -E -b -d $Database -i $SeedScript
    if ($LASTEXITCODE -ne 0) { throw "Seed fallito (sqlcmd exit $LASTEXITCODE)" }
}

Write-Host "Database $Database ripristinato."
