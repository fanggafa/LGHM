# Builds the single-file release executable.
#
# This is the only place the packaging rules live: CI and the release workflow
# both call this script instead of repeating the same publish-and-verify steps,
# so a local build and a shipped build cannot drift apart.
#
# Three things here are not optional:
#   * "dotnet clean" first - the requested execution level is baked into the
#     apphost, and publish silently reuses the cached apphost in obj/. Skipping
#     the clean is how the app once shipped as asInvoker while the manifest said
#     requireAdministrator, which made the CPU temperature read as "--".
#   * the manifest check - verifies the string actually landed in the binary.
#   * the size check - a jump means trimming stopped working, usually because a
#     new dependency dragged in an untrimmed assembly.
#
#   .\build.ps1                     # -> dist\LGHM.exe + SHA256SUMS.txt
#   .\build.ps1 -SelfTest           # 出包后立刻跑一次 --selftest（需管理员）
#   .\build.ps1 -Output release     # 刷新仓库里随包分发的那个产物
#   .\build.ps1 -Installer          # 另外用 Inno Setup 压出 dist\LGHM-Setup.exe
param(
    [string]$Configuration = "Release",
    [string]$Output = (Join-Path $PSScriptRoot "dist"),
    [string]$Dotnet = "",
    # 24 MB rather than 22: the embedded PawnIO installer is 3.4 MB of the budget,
    # so keeping the old number would leave barely a megabyte for real code.
    [int]$MaxMegabytes = 24,
    # The setup compresses the same single file with lzma2; a jump here means the
    # compression settings or the payload changed.
    [int]$MaxSetupMegabytes = 16,
    [string]$Iscc = "",
    [switch]$Installer,
    [switch]$SelfTest,
    [switch]$SkipDriver
)

$ErrorActionPreference = "Stop"

# Resolve the output directory once, up front: "dotnet publish -o" treats a
# relative path as relative to the caller, while Inno resolves its OutputDir
# relative to the .iss file. Normalising here means "-Output dist" lands in one
# place no matter which tool writes the file.
if (-not [System.IO.Path]::IsPathRooted($Output)) {
    $Output = Join-Path (Get-Location).Path $Output
}

# Resolve a dotnet host that actually has an SDK. A machine can have the runtime
# only, in which case "dotnet publish" fails with "No .NET SDKs were found".
if (-not $Dotnet) {
    $Dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
}
if (-not $Dotnet -and $env:DOTNET_ROOT) {
    $candidate = Join-Path $env:DOTNET_ROOT "dotnet.exe"
    if (Test-Path $candidate) { $Dotnet = $candidate }
}
if (-not $Dotnet -or -not (Test-Path $Dotnet)) {
    throw "dotnet not found. Install the .NET 8 SDK, or pass -Dotnet <path to dotnet.exe>."
}
$sdks = & $Dotnet --list-sdks
if (-not $sdks) {
    throw "$Dotnet has no SDK installed. Install the .NET 8 SDK, or pass -Dotnet <path to a SDK host>."
}

# Inno Setup ships per-user (winget) or machine-wide (choco / the vendor's own
# installer); check both and fall back to PATH so CI needs no extra hint.
function Resolve-Iscc {
    param([string]$Explicit)
    if ($Explicit) {
        if (Test-Path $Explicit) { return (Resolve-Path $Explicit).Path }
        throw "-Iscc points at a path that does not exist: $Explicit"
    }
    $candidates = @(
        (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe"),
        "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
        "C:\Program Files\Inno Setup 6\ISCC.exe"
    )
    foreach ($candidate in $candidates) {
        if ($candidate -and (Test-Path $candidate)) { return $candidate }
    }
    $onPath = Get-Command iscc -ErrorAction SilentlyContinue
    if ($onPath) { return $onPath.Source }
    return $null
}

$project = Join-Path $PSScriptRoot "src\LGHM\LGHM.csproj"
$exe = Join-Path $Output "LGHM.exe"

# ---------------------------------------------------------------- PawnIO setup
# The app installs the PawnIO kernel driver itself on first run, which only works
# if the official setup binary is embedded. It is not committed (3 MB of someone
# else's signed installer has no business in the source tree), so fetch it here
# and pin the hash: an unsigned or tampered download must never reach a release.
#
# 2.2.0 is the current upstream build; 2.1.0 is what LibreHardwareMonitor ships
# and serves as the fallback when the release CDN is unreachable.
$driverDir = Join-Path $PSScriptRoot "src\LGHM\Resources"
$driverFile = Join-Path $driverDir "PawnIO_setup.exe"
$driverSources = @(
    @{ Url = "https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe"
       Sha256 = "1f519a22e47187f70a1379a48ca604981c4fcf694f4e65b734aaa74a9fba3032" },
    @{ Url = "https://raw.githubusercontent.com/LibreHardwareMonitor/LibreHardwareMonitor/master/LibreHardwareMonitor.Windows.Forms/Resources/PawnIO_setup.exe"
       Sha256 = "a3a46226c5e2824f4cdd42be0eecbabfc672c86f7889710f5ab1e6ad385b47a0" }
)

function Get-DrivenSetup {
    if (Test-Path $driverFile) {
        $h = (Get-FileHash $driverFile -Algorithm SHA256).Hash.ToLower()
        if ($driverSources | Where-Object { $_.Sha256 -eq $h }) {
            Write-Host "pawnio: cached (sha256 $($h.Substring(0, 12))...)"
            return
        }
        Write-Host "pawnio: cached copy does not match a known hash, refetching"
        Remove-Item $driverFile -Force
    }

    New-Item -ItemType Directory -Force -Path $driverDir | Out-Null
    foreach ($src in $driverSources) {
        $tmp = "$driverFile.part"
        try {
            Invoke-WebRequest -Uri $src.Url -OutFile $tmp -UseBasicParsing -TimeoutSec 180
        }
        catch {
            Write-Warning "pawnio: download failed from $($src.Url): $($_.Exception.Message)"
            Remove-Item $tmp -Force -ErrorAction SilentlyContinue
            continue
        }

        $h = (Get-FileHash $tmp -Algorithm SHA256).Hash.ToLower()
        if ($h -ne $src.Sha256) {
            Write-Warning "pawnio: hash mismatch from $($src.Url) (got $h), trying next source"
            Remove-Item $tmp -Force -ErrorAction SilentlyContinue
            continue
        }

        Move-Item -Force $tmp $driverFile
        Write-Host "pawnio: fetched (sha256 $($h.Substring(0, 12))...)"
        return
    }

    Write-Warning "pawnio: could not obtain the installer. The build still works, but first-run driver installation is disabled."
}

if ($SkipDriver) {
    Write-Host "pawnio: skipped (-SkipDriver); the app will not be able to install the driver itself"
}
else {
    Get-DrivenSetup
}

$version = (Select-String -Path $project -Pattern '<Version>([^<]+)</Version>').Matches[0].Groups[1].Value
if (-not $version) { throw "cannot read <Version> from $project" }

# publish cannot overwrite a running executable (locked image). Not being able to
# stop one is a warning, not an error: the copy the user is running usually lives
# somewhere else (a desktop shortcut, an older install) and does not matter here.
# The old name is included because an install upgraded from 0.6.0 may still be up.
foreach ($name in @("LGHM", "LiquidGlassMon")) {
    Get-Process $name -ErrorAction SilentlyContinue | ForEach-Object {
        try { $_.Kill() }
        catch { Write-Warning "cannot stop $name (pid $($_.Id)): $($_.Exception.Message)" }
    }
}
Start-Sleep -Milliseconds 400

& $Dotnet clean $project -c $Configuration -v q --nologo
if ($LASTEXITCODE -ne 0) { throw "dotnet clean failed" }

& $Dotnet publish $project -c $Configuration -r win-x64 -o $Output -v q --nologo
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }

if (-not (Test-Path $exe)) { throw "publish produced no executable at $exe" }

$bytes = (Get-Item $exe).Length
$sizeMb = $bytes / 1MB
if ($sizeMb -gt $MaxMegabytes) {
    throw ("single file grew to {0:N2} MB, over the {1} MB budget - trimming probably regressed" -f $sizeMb, $MaxMegabytes)
}

# A single-file publish must not scatter dependencies next to the exe. The other
# names are this script's own output: current artefacts, the legacy asset alias,
# and whatever a previous build of a pre-rename checkout left behind.
$allowed = @("LGHM.exe", "LiquidGlassMon.exe", "SHA256SUMS.txt",
             "LGHM-Setup.exe", "LiquidGlassMon-Setup.exe")
$extra = Get-ChildItem $Output -File | Where-Object { $_.Name -notin $allowed }
if ($extra) { throw "publish emitted loose files: $($extra.Name -join ', ')" }

$latin1 = [System.Text.Encoding]::GetEncoding(28591)
$raw = $latin1.GetString([System.IO.File]::ReadAllBytes($exe))
if ($raw -notmatch 'requireAdministrator') {
    throw "manifest check failed: requireAdministrator is missing from the executable"
}

$hash = (Get-FileHash $exe -Algorithm SHA256).Hash.ToLower()

# ---------------------------------------------------------------- legacy alias
# Every build before 0.7.0 looks for an asset literally named LiquidGlassMon.exe
# and treats "no such asset" as a broken release. Shipping the same bytes under
# that name for one cycle is what lets a 0.6.0 install update itself instead of
# getting stuck forever. Delete this block once 0.6.0 is out of the wild.
$legacyExe = Join-Path $Output "LiquidGlassMon.exe"
Copy-Item $exe $legacyExe -Force

# ---------------------------------------------------------------- installer
# Optional second artefact: the same single file, wrapped in an Inno Setup
# wizard so users get a directory page, shortcuts and an uninstall entry. Off by
# default - a plain build (and the CI "package" job) needs no Inno toolchain.
$setup = Join-Path $Output "LGHM-Setup.exe"
$setupHash = ""
$setupMb = 0.0

if ($Installer) {
    $isccPath = Resolve-Iscc -Explicit $Iscc
    if (-not $isccPath) {
        throw "Inno Setup 6 compiler (ISCC.exe) not found. Install it with 'winget install JRSoftware.InnoSetup', or pass -Iscc <path>."
    }

    $iss = Join-Path $PSScriptRoot "installer\LGHM.iss"
    $icon = Join-Path $PSScriptRoot "src\LGHM\Resources\lghm.ico"
    if (-not (Test-Path $iss)) { throw "installer script missing at $iss" }
    if (-not (Test-Path $icon)) { throw "icon missing at $icon (generate it with --make-icon)" }

    # Inno resolves a relative OutputDir against the .iss file, not the current
    # directory, so "-Output dist" would drop the setup in installer\dist. Hand
    # ISCC absolute paths for everything.
    $outDir = (Resolve-Path -Path $Output).Path
    $exePath = Join-Path $outDir "LGHM.exe"

    # One argv entry per define; ISCC strips the quoting the shell added, so a
    # path with spaces arrives intact.
    & $isccPath "/DAppVersion=$version" "/DSourceExe=$exePath" "/DOutDir=$outDir" "/DIconFile=$icon" "/Qp" $iss
    if ($LASTEXITCODE -ne 0) { throw "ISCC failed with exit code $LASTEXITCODE" }
    if (-not (Test-Path $setup)) { throw "ISCC produced no setup at $setup" }

    $setupMb = (Get-Item $setup).Length / 1MB
    if ($setupMb -gt $MaxSetupMegabytes) {
        throw ("setup grew to {0:N2} MB, over the {1} MB budget - check the lzma2 settings or the payload" -f $setupMb, $MaxSetupMegabytes)
    }
    $setupHash = (Get-FileHash $setup -Algorithm SHA256).Hash.ToLower()
}

# Hand-written rather than Out-File: that cmdlet always emits CRLF, and the stray
# \r becomes part of the file name for sha256sum on macOS and Linux.
# LGHM.exe stays the first line: the in-app updater matches the entry that ends
# with its own asset name. The legacy alias is listed right after it so a 0.6.0
# updater finds a hash for the name it knows.
$sums = "$hash  LGHM.exe`n$hash  LiquidGlassMon.exe`n"
if ($setupHash) { $sums += "$setupHash  LGHM-Setup.exe`n" }
[System.IO.File]::WriteAllText((Join-Path $Output "SHA256SUMS.txt"), $sums, [System.Text.Encoding]::ASCII)

Write-Host ("version: {0}" -f $version)
Write-Host ("exe:     {0} ({1:N2} MB)" -f $exe, $sizeMb)
if ($setupHash) { Write-Host ("setup:   {0} ({1:N2} MB)" -f $setup, $setupMb) }
Write-Host "manifest: requireAdministrator OK"
Write-Host "sha256:  $hash"
if ($setupHash) { Write-Host "sha256:  $setupHash (setup)" }

if ($SelfTest) {
    $principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        # requireAdministrator blocks a non-elevated launch outright, so this is
        # reported rather than thrown: the artefact itself is still valid.
        Write-Warning "--selftest skipped: this shell is not elevated, and the executable demands administrator."
    }
    else {
        $report = Join-Path $env:TEMP "lghm-selftest.txt"
        $proc = Start-Process -FilePath $exe -ArgumentList "--selftest", $report -PassThru -Wait
        if ($proc.ExitCode -ne 0) { throw "--selftest exited with $($proc.ExitCode)" }
        if (-not (Test-Path $report)) { throw "--selftest produced no report" }
        Get-Content $report | Where-Object { $_ -match '^(admin|sensors_ok|pawnio|cpu_temp|cpu_fan|board_temp|gpu_temp)' }
    }
}
