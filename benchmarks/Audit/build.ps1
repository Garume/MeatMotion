# Builds a Release player of this project for each scripting backend: Build-<backend>/Audit.exe.
#   ./build.ps1 -Editor "<path to Unity.exe 6000.7>" [-Backends Mono2x,IL2CPP,CoreCLR]
param([Parameter(Mandatory = $true)][string]$Editor, [string[]]$Backends = @('Mono2x', 'IL2CPP', 'CoreCLR'))
$ErrorActionPreference = "Stop"
$project = $PSScriptRoot
if ($Backends.Count -eq 1) { $Backends = $Backends[0].Split(',') }
foreach ($backend in $Backends) {
    $env:MEAT_BACKEND = $backend
    $env:MEAT_DEFINES = ""
    $env:MEAT_SUFFIX = ""
    $log = "$project/build-$backend.log"
    $p = Start-Process $Editor -WindowStyle Hidden -ArgumentList "-batchmode -nographics -quit -projectPath `"$project`" -buildTarget Win64 -executeMethod AuditBuild.Build -logFile `"$log`"" -PassThru
    $p.WaitForExit()
    if ($p.ExitCode -ne 0 -or !(Test-Path "$project/Build-$backend/Audit.exe")) { throw "$backend build failed. See $log" }
    Write-Output "built $backend"
}
