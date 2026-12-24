# For a database made before the app moved to Entity Framework Core (it has the table __MigrationHistory).
# Its tables are already right, so the first migration must not create them again: this notes it as applied.
# Run it once, after Add-Migration InitialCreate and before Update-Database. It changes nothing else.
#
#   powershell -ExecutionPolicy Bypass -File tools\mark-baseline.ps1
#   powershell -ExecutionPolicy Bypass -File tools\mark-baseline.ps1 -ConnectionString "Data Source=...;Initial Catalog=..."

param([string] $ConnectionString)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$lastOldMigration = '202612231701355_AddInvoiceAmountPaid'

function Stop-WithMessage($text) { Write-Host $text -ForegroundColor Red; exit 1 }

$files = @(Get-ChildItem (Join-Path $root 'Dukkan.Data\Migrations\*_InitialCreate.cs') -ErrorAction SilentlyContinue)
if ($files.Count -ne 1) { Stop-WithMessage 'Expected one InitialCreate migration in Dukkan.Data\Migrations. Run "Add-Migration InitialCreate" first.' }
$migration = $files[0].BaseName

$project = Get-Content (Join-Path $root 'Dukkan.Data\Dukkan.Data.csproj') -Raw
$version = [regex]::Match($project, 'Microsoft\.EntityFrameworkCore\.SqlServer" Version="([^"]+)"').Groups[1].Value

if (-not $ConnectionString) {
    $settings = Get-Content (Join-Path $root 'Dukkan.Web\appsettings.json') -Raw | ConvertFrom-Json
    $ConnectionString = $settings.ConnectionStrings.DefaultConnection
}

$connection = New-Object System.Data.SqlClient.SqlConnection $ConnectionString
$connection.Open()
try {
    $command = $connection.CreateCommand()
    [void] $command.Parameters.AddWithValue('@migration', $migration)
    [void] $command.Parameters.AddWithValue('@version', $version)
    [void] $command.Parameters.AddWithValue('@old', $lastOldMigration)

    $command.CommandText = "SELECT CASE WHEN OBJECT_ID('dbo.__MigrationHistory') IS NULL THEN 0 ELSE 1 END"
    if ($command.ExecuteScalar() -eq 0) { Stop-WithMessage "$($connection.Database) was not made by an older version of the app. Run Update-Database instead." }

    $command.CommandText = 'SELECT COUNT(*) FROM dbo.__MigrationHistory WHERE MigrationId = @old'
    if ($command.ExecuteScalar() -eq 0) { Stop-WithMessage "$($connection.Database) misses older migrations (the last one is $lastOldMigration). Update it with the version tagged before-net10 first." }

    $command.CommandText = @'
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID('dbo.__EFMigrationsHistory') IS NULL
    CREATE TABLE dbo.__EFMigrationsHistory (
        MigrationId nvarchar(150) NOT NULL,
        ProductVersion nvarchar(32) NOT NULL,
        CONSTRAINT PK___EFMigrationsHistory PRIMARY KEY (MigrationId)
    );
INSERT dbo.__EFMigrationsHistory (MigrationId, ProductVersion)
SELECT @migration, @version WHERE NOT EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory);
SELECT @@ROWCOUNT;
COMMIT;
'@
    if ($command.ExecuteScalar() -eq 1) { Write-Host "Done: $($connection.Database) is marked as having $migration. Now run Update-Database." }
    else { Write-Host "Nothing to do: $($connection.Database) is already marked." }
}
finally { $connection.Close() }
