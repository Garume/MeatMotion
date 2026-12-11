# Builds a Release player of this project for each scripting backend: Build-<backend><suffix>/Audit.exe, and
# writes what it was built from to Build-<backend><suffix>/sources.txt (stamp.sh; run.sh requires it).
#   ./build.ps1 -Editor "<path to Unity.exe 6000.7>" [-Backends Mono2x,IL2CPP,CoreCLR] [-Suffix -020] [-Defines X;Y]
param([Parameter(Mandatory = $true)][string]$Editor, [string[]]$Backends = @('Mono2x', 'IL2CPP', 'CoreCLR'),
      [string]$Defines = "", [string]$Suffix = "")
$ErrorActionPreference = "Stop"
$project = $PSScriptRoot
if ($Backends.Count -eq 1) { $Backends = $Backends[0].Split(',') }
# A fresh checkout has no packages-lock.json or package cache yet: open the project once so Unity resolves the
# packages (stamp.sh reads both before the first build).
if (!(Test-Path "$project/Packages/packages-lock.json") -or !(Get-ChildItem "$project/Library/PackageCache" -Filter 'com.annulusgames.lit-motion@*' -ErrorAction SilentlyContinue)) {
    $p = Start-Process $Editor -WindowStyle Hidden -ArgumentList "-batchmode -nographics -quit -projectPath `"$project`" -logFile `"$project/resolve.log`"" -PassThru
    $p.WaitForExit()
    if ($p.ExitCode -ne 0) { throw "Unity could not open the project to resolve packages. See $project/resolve.log" }
}
foreach ($backend in $Backends) {
    $env:MEAT_BACKEND = $backend
    $env:MEAT_DEFINES = $Defines
    $env:MEAT_SUFFIX = $Suffix
    $log = "$project/build-$backend$Suffix.log"
    # The sources before the build; stamp.sh compares them after it, so a file edited meanwhile fails the build.
    & bash (($project -replace '\\', '/') + "/stamp.sh") "Build-$backend$Suffix" pre
    if ($LASTEXITCODE -ne 0) { throw "stamp.sh (before the build) failed for Build-$backend$Suffix" }
    $p = Start-Process $Editor -WindowStyle Hidden -ArgumentList "-batchmode -nographics -quit -projectPath `"$project`" -buildTarget Win64 -executeMethod AuditBuild.Build -logFile `"$log`"" -PassThru
    $p.WaitForExit()
    if ($p.ExitCode -ne 0 -or !(Test-Path "$project/Build-$backend$Suffix/Audit.exe")) { throw "$backend build failed. See $log" }
    & bash (($project -replace '\\', '/') + "/stamp.sh") "Build-$backend$Suffix"
    if ($LASTEXITCODE -ne 0) { throw "stamp.sh failed for Build-$backend$Suffix" }
    Write-Output "built $backend"
}
