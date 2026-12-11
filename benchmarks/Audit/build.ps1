# Builds a Release player of this project for each scripting backend: Build-<backend><suffix>/Audit.exe, and
# writes what it was built from to Build-<backend><suffix>/sources.txt (stamp.sh; run.sh requires it).
#   ./build.ps1 -Editor "<path to Unity.exe 6000.7>" [-Backends Mono2x,IL2CPP,CoreCLR] [-Suffix -020] [-Defines 'X;Y']
param([Parameter(Mandatory = $true)][string]$Editor, [string[]]$Backends = @('Mono2x', 'IL2CPP', 'CoreCLR'),
      [string]$Defines = "", [string]$Suffix = "")
$ErrorActionPreference = "Stop"
$project = $PSScriptRoot
if ($Backends.Count -eq 1) { $Backends = $Backends[0].Split(',') }
# Git's bash (the scripts need Git Bash's py and cygpath; "bash" on PATH may be WSL's, which cannot read these paths).
$git = (Get-Command git -ErrorAction SilentlyContinue).Source
$bash = if ($git) { @((Join-Path (Split-Path (Split-Path $git)) 'bin\bash.exe'), (Join-Path (Split-Path (Split-Path (Split-Path $git))) 'bin\bash.exe')) | Where-Object { Test-Path $_ } | Select-Object -First 1 }
if (!$bash) { throw "Git Bash not found (bin\bash.exe next to git's directory)" }
# Unity resolves the packages when it opens the project. Open it once first when there is nothing resolved yet (a
# fresh checkout), when the lock is not for the LitMotion commit the manifest asks for, or when the cache holds
# more than one LitMotion (stale copies are removed first: Unity fetches the package again). stamp.sh reads both.
$caches = @(Get-ChildItem "$project/Library/PackageCache" -Directory -Filter 'com.annulusgames.lit-motion@*' -ErrorAction SilentlyContinue)
$want = [regex]::Match((Get-Content "$project/Packages/manifest.json" -Raw), '"com\.annulusgames\.lit-motion"\s*:\s*"[^"]*#([0-9a-f]+)"').Groups[1].Value
$locked = if (Test-Path "$project/Packages/packages-lock.json") { (Get-Content "$project/Packages/packages-lock.json" -Raw | ConvertFrom-Json).dependencies.'com.annulusgames.lit-motion'.hash }
if ($caches.Count -gt 1) { $caches | Remove-Item -Recurse -Force; $caches = @() }
if ($caches.Count -eq 0 -or !$locked -or $locked -ne $want) {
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
    & $bash (($project -replace '\\', '/') + "/stamp.sh") "Build-$backend$Suffix" pre
    if ($LASTEXITCODE -ne 0) { throw "stamp.sh (before the build) failed for Build-$backend$Suffix" }
    $p = Start-Process $Editor -WindowStyle Hidden -ArgumentList "-batchmode -nographics -quit -projectPath `"$project`" -buildTarget Win64 -executeMethod AuditBuild.Build -logFile `"$log`"" -PassThru
    $p.WaitForExit()
    if ($p.ExitCode -ne 0 -or !(Test-Path "$project/Build-$backend$Suffix/Audit.exe")) { throw "$backend build failed. See $log" }
    & $bash (($project -replace '\\', '/') + "/stamp.sh") "Build-$backend$Suffix"
    if ($LASTEXITCODE -ne 0) { throw "stamp.sh failed for Build-$backend$Suffix" }
    Write-Output "built $backend"
}
