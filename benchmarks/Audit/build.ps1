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
# Next to git.exe (cmd\ or bin\, or mingw64\bin\), or found from git's own exec path (a shim, such as scoop's).
$exec = if ($git) { (& git --exec-path 2>$null) -replace '/', '\' }
$bash = if ($git) { @((Join-Path (Split-Path (Split-Path $git)) 'bin\bash.exe'), (Join-Path (Split-Path (Split-Path (Split-Path $git))) 'bin\bash.exe'),
                      $(if ($exec) { Join-Path (Split-Path (Split-Path (Split-Path $exec))) 'bin\bash.exe' })) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1 }
if (!$bash) { throw "Git Bash not found (bin\bash.exe next to git's directory)" }
# Unity resolves the packages when it opens the project. Resolve from scratch (no lock, no LitMotion in the
# cache, so Unity fetches the commit the manifest asks for) when nothing is resolved yet (a fresh checkout), when
# the lock is not for that commit, or when the cache holds more than one LitMotion; then require exactly that: one
# LitMotion in the cache and a lock for the manifest's commit. stamp.sh reads both. (The cache's directory does
# not name its commit: a copy edited by hand under a matching lock is not detected.)
$cacheRoot = [IO.Path]::GetFullPath((Join-Path $project "Library/PackageCache"))
function Get-LitCaches { @(Get-ChildItem -LiteralPath $cacheRoot -Directory -Filter 'com.annulusgames.lit-motion@*' -ErrorAction SilentlyContinue) }
function Get-LitLocked { if (Test-Path "$project/Packages/packages-lock.json") { (Get-Content "$project/Packages/packages-lock.json" -Raw | ConvertFrom-Json).dependencies.'com.annulusgames.lit-motion'.hash } }
$want = [regex]::Match((Get-Content "$project/Packages/manifest.json" -Raw), '"com\.annulusgames\.lit-motion"\s*:\s*"[^"]*#([0-9a-f]+)"').Groups[1].Value
if (!$want) { throw "Packages/manifest.json does not ask for a LitMotion commit (...#<commit>)" }
$caches = @(Get-LitCaches)
if ($caches.Count -ne 1 -or (Get-LitLocked) -ne $want) {
    # A first import can have no Library at all. Only reset a cache under this project.
    foreach ($path in @("$project/Library", $cacheRoot, "$project/Packages") + $caches.FullName) {
        if ($path -and (Test-Path -LiteralPath $path) -and
            ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Unexpected link in package path: $path"
        }
    }
    foreach ($cache in $caches) {
        $absolute = (Resolve-Path -LiteralPath $cache.FullName).ProviderPath
        if ([IO.Path]::GetDirectoryName($absolute) -ne $cacheRoot -or
            [IO.Path]::GetFileName($absolute) -notlike 'com.annulusgames.lit-motion@*') {
            throw "Unexpected package cache: $absolute"
        }
        Remove-Item -LiteralPath $absolute -Recurse -Force
    }
    $lockPath = Join-Path $project "Packages/packages-lock.json"
    if (Test-Path -LiteralPath $lockPath -PathType Leaf) { Remove-Item -LiteralPath $lockPath -Force }
    $p = Start-Process $Editor -WindowStyle Hidden -ArgumentList "-batchmode -nographics -quit -projectPath `"$project`" -logFile `"$project/resolve.log`"" -PassThru
    $p.WaitForExit()
    if ($p.ExitCode -ne 0) { throw "Unity could not open the project to resolve packages. See $project/resolve.log" }
    if (@(Get-LitCaches).Count -ne 1 -or (Get-LitLocked) -ne $want) { throw "after resolving, the cache or the lock is not LitMotion $want. See $project/resolve.log" }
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
