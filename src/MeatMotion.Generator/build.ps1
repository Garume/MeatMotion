param([switch]$Verify, [switch]$NoRestore)
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'MeatMotion.Generator.csproj'
$source = Join-Path $PSScriptRoot 'bin\Release\netstandard2.0\MeatMotion.Generator.dll'
$destination = Join-Path $PSScriptRoot '..\MeatMotion\Assets\MeatMotion\Runtime\Bulk\Generators\MeatMotion.Generator.dll'
$options = @('build', $project, '--configuration', 'Release', '--nologo', '-p:UseSharedCompilation=false')
if ($NoRestore) { $options += '--no-restore' }
& dotnet @options
if ($LASTEXITCODE -ne 0) { throw 'Source generator build failed' }

if (!(Test-Path -LiteralPath "$destination.meta")) { throw 'Missing Unity analyzer metadata' }
if (!$Verify) { Copy-Item -LiteralPath $source -Destination $destination -Force }
$expected = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash
$actual = (Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash
if ($actual -ne $expected) { throw 'Bundled analyzer differs from the local build. See README.md for SDK details.' }
"MeatMotion.Generator.dll SHA-256 $actual"
