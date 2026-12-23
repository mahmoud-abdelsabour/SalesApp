# Rewrites Dukkan.Tests\Database\schema.sql from the app's migrations.
# Run it after adding a migration (build the solution first). It only writes a script: no database is changed.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$build = "$root\Dukkan.Data\bin\Debug\net10.0"
$packages = (dotnet nuget locals global-packages --list) -replace '^global-packages: ', ''

# a database name that doesn't exist, so the real one is never involved
$output = & dotnet exec --depsfile "$build\Dukkan.Data.deps.json" --runtimeconfig "$build\Dukkan.Data.runtimeconfig.json" `
    --additionalprobingpath $packages.TrimEnd('\') "$packages\entityframework\6.5.2\tools\net6.0\any\ef6.dll" `
    database update --script --source 0 --assembly "$build\Dukkan.Data.dll" --project-dir "$root\Dukkan.Data" `
    --connection-string 'Data Source=.;Initial Catalog=DukkanTests_Schema;Integrated Security=True' --connection-provider System.Data.SqlClient --prefix-output
if ($LASTEXITCODE -ne 0) { $output; throw 'The script could not be written.' }

$sql = $output | Where-Object { $_ -like 'data:*' } | ForEach-Object { $_.Substring([Math]::Min(9, $_.Length)) }
[IO.File]::WriteAllLines("$PSScriptRoot\Dukkan.Tests\Database\schema.sql", [string[]]$sql)
'schema.sql is up to date.'
