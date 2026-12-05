# Builds the Flight Tools installers: publish the app SELF-CONTAINED (the .NET runtime is bundled, so players do not
# have to install anything else), then compile installer\FlightTools.iss twice with Inno Setup:
#   FlightTools-Setup-<version>.exe   full installer (Flight Tools + .NET)
#   FlightTools-Update-<version>.exe  small update (Flight Tools' own files only, for PCs already on the same .NET)
# and write installer\Output\latest.json (sizes + SHA-256 of both), which the GitHub "Release" workflow signs and
# publishes. Nothing is signed on this PC: the update signing key lives only in GitHub's secrets (and offline).
#
# On your PC it works offline: the .NET runtime packs come from the local NuGet cache (telemetry off, no packages).
# -SetVersion 0.2.0 sets the version for this build (every update needs a higher number). Without it, the <Version>
# in FlightTools.csproj is used. -Online (used by GitHub) lets dotnet fetch the newest .NET 10 runtime pack instead.
param([string]$SetVersion, [switch]$Online)   # (PowerShell names ignore case, so not $Version)
$ErrorActionPreference = "Stop"
$repo = Split-Path $PSScriptRoot -Parent
$proj = Join-Path $repo "app\FlightTools\FlightTools.csproj"
$publish = Join-Path $repo "app\FlightTools\bin\Release\net10.0-windows\publish"
$out = Join-Path $repo "installer\Output"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = 1; $env:DOTNET_NOLOGO = 1; $env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = 1

$version = ([xml](Get-Content $proj)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if ($SetVersion) {
    if ($SetVersion -notmatch '^\d+\.\d+\.\d+$') { throw "Version must look like 0.2.0" }
    $version = $SetVersion
}

$dotnet = if ($Online) { "dotnet" } else { "C:\Program Files\dotnet\dotnet.exe" }
$publishArgs = @("publish", $proj, "-c", "Release", "-r", "win-x64", "--self-contained", "true", "-p:Version=$version", "-o", $publish)
if (-not $Online) {
    # Use the newest .NET 10 desktop runtime pack already on this PC, so no download is needed.
    # Rebuild after installing a newer .NET 10 patch to ship its security fixes.
    $packs = Join-Path $env:USERPROFILE ".nuget\packages\microsoft.windowsdesktop.app.runtime.win-x64"
    $runtimePack = Get-ChildItem $packs -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name -like "10.*" } |
        Sort-Object { [version]$_.Name } | Select-Object -Last 1 -ExpandProperty Name
    if (-not $runtimePack) { throw "No .NET 10 desktop runtime pack in the NuGet cache ($packs)" }
    $publishArgs += "-p:RuntimeFrameworkVersion=$runtimePack"
}

if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
& $dotnet @publishArgs
if ($LASTEXITCODE -ne 0) { throw "publish failed" }
& $dotnet build-server shutdown | Out-Null

# The .NET version that got bundled (the app compares it with Environment.Version to pick the small update).
$config = Get-Content (Join-Path $publish "FlightTools.runtimeconfig.json") -Raw | ConvertFrom-Json
$runtime = ($config.runtimeOptions.includedFrameworks | Where-Object { $_.name -eq "Microsoft.NETCore.App" }).version
if ($runtime -notmatch '^\d+\.\d+\.\d+$') { throw "Could not read the bundled .NET version ($runtime)" }
# "+wf": this bundle also carries Windows Forms (for the tray icon). Bundles from before it did not, so a PC on one of
# those gets the full installer once instead of the small update.
$runtime = "$runtime+wf"
Set-Content (Join-Path $publish "flighttools-runtime.txt") $runtime -Encoding ascii -NoNewline

$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw "Inno Setup 6 (ISCC.exe) not found" }
# Only this version's files are replaced; earlier installers (and anything pointing at them) are left alone.
if (Test-Path $out) { Get-ChildItem $out -File | Where-Object { $_.Name -like "FlightTools-*-$version.exe*" -or $_.Name -eq "latest.json" } | Remove-Item -Force }
$iss = Join-Path $repo "installer\FlightTools.iss"
& $iscc /Q "/DAppVersion=$version" "/DPublishDir=$publish" "/DSelfContained" $iss
if ($LASTEXITCODE -ne 0) { throw "full installer compile failed" }
& $iscc /Q "/DAppVersion=$version" "/DPublishDir=$publish" "/DSmallUpdate" "/DRuntime=$runtime" $iss
if ($LASTEXITCODE -ne 0) { throw "small update compile failed" }

function Entry($name) {
    $f = Get-Item (Join-Path $out $name)
    [ordered]@{ file = $f.Name; sha256 = (Get-FileHash $f.FullName -Algorithm SHA256).Hash.ToLower(); size = $f.Length }
}
$full = Entry "FlightTools-Setup-$version.exe"
$small = Entry "FlightTools-Update-$version.exe"
foreach ($e in $full, $small) { "$($e.sha256)  $($e.file)" | Set-Content (Join-Path $out "$($e.file).sha256") -Encoding ascii }

# The list the app reads (after GitHub signs it). Plain ASCII, no BOM, so the signed bytes are exactly these.
$manifest = [ordered]@{ product = "FlightTools"; version = $version; runtime = $runtime; full = $full; small = $small }
[IO.File]::WriteAllText((Join-Path $out "latest.json"), ($manifest | ConvertTo-Json -Compress) + "`n", [Text.Encoding]::ASCII)

"Built version $version (.NET $runtime bundled)"
"  full:  $($full.file)  $([math]::Round($full.size / 1MB, 1)) MB"
"  small: $($small.file)  $([math]::Round($small.size / 1MB, 1)) MB"
