# Rewrites Dukkan.Tests\Database\schema.sql from the app's migrations.
# Run it after adding a migration (build the solution first). It only writes a script: no database is changed.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$config = Join-Path $env:TEMP 'dukkan-tests-schema.config'

# a database name that doesn't exist, so the real one is never involved
(Get-Content "$root\Dukkan.Web\Web.config" -Raw) -replace 'Initial Catalog=[^;]+', 'Initial Catalog=DukkanTests_Schema' | Set-Content $config -Encoding utf8

$output = & "$root\packages\EntityFramework.6.5.2\tools\net45\any\ef6.exe" database update --script --source 0 `
    --assembly "$root\Dukkan.Web\bin\Dukkan.Data.dll" --project-dir "$root\Dukkan.Data" --config $config --prefix-output
if ($LASTEXITCODE -ne 0) { $output; throw 'The script could not be written.' }

$sql = $output | Where-Object { $_ -like 'data:*' } | ForEach-Object { $_.Substring([Math]::Min(9, $_.Length)) }
[IO.File]::WriteAllLines("$PSScriptRoot\Dukkan.Tests\Database\schema.sql", [string[]]$sql)
Remove-Item $config
'schema.sql is up to date.'
