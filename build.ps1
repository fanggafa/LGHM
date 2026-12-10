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
#   .\build.ps1                     # -> dist\LiquidGlassMon.exe + SHA256SUMS.txt
#   .\build.ps1 -SelfTest           # 出包后立刻跑一次 --selftest（需管理员）
#   .\build.ps1 -Output release     # 刷新仓库里随包分发的那个产物
param(
    [string]$Configuration = "Release",
    [string]$Output = (Join-Path $PSScriptRoot "dist"),
    [string]$Dotnet = "",
    # 24 MB rather than 22: the embedded PawnIO installer is 3.4 MB of the budget,
    # so keeping the old number would leave barely a megabyte for real code.
    [int]$MaxMegabytes = 24,
    [switch]$SelfTest,
    [switch]$SkipDriver
)

$ErrorActionPreference = "Stop"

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

$project = Join-Path $PSScriptRoot "src\LiquidGlassMon\LiquidGlassMon.csproj"
$exe = Join-Path $Output "LiquidGlassMon.exe"

# ---------------------------------------------------------------- PawnIO setup
# The app installs the PawnIO kernel driver itself on first run, which only works
# if the official setup binary is embedded. It is not committed (3 MB of someone
# else's signed installer has no business in the source tree), so fetch it here
# and pin the hash: an unsigned or tampered download must never reach a release.
#
# 2.2.0 is the current upstream build; 2.1.0 is what LibreHardwareMonitor ships
# and serves as the fallback when the release CDN is unreachable.
$driverDir = Join-Path $PSScriptRoot "src\LiquidGlassMon\Resources"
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

# publish cannot overwrite a running executable (locked image).
Get-Process LiquidGlassMon -ErrorAction SilentlyContinue | Stop-Process -Force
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

# A single-file publish must not scatter dependencies next to the exe.
$extra = Get-ChildItem $Output -File | Where-Object { $_.Name -ne "LiquidGlassMon.exe" -and $_.Name -ne "SHA256SUMS.txt" }
if ($extra) { throw "publish emitted loose files: $($extra.Name -join ', ')" }

$latin1 = [System.Text.Encoding]::GetEncoding(28591)
$raw = $latin1.GetString([System.IO.File]::ReadAllBytes($exe))
if ($raw -notmatch 'requireAdministrator') {
    throw "manifest check failed: requireAdministrator is missing from the executable"
}

$hash = (Get-FileHash $exe -Algorithm SHA256).Hash.ToLower()
# Hand-written rather than Out-File: that cmdlet always emits CRLF, and the stray
# \r becomes part of the file name for sha256sum on macOS and Linux.
[System.IO.File]::WriteAllText((Join-Path $Output "SHA256SUMS.txt"),
    "$hash  LiquidGlassMon.exe`n", [System.Text.Encoding]::ASCII)

Write-Host ("version: {0}" -f $version)
Write-Host ("exe:     {0} ({1:N2} MB)" -f $exe, $sizeMb)
Write-Host "manifest: requireAdministrator OK"
Write-Host "sha256:  $hash"

if ($SelfTest) {
    $principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        # requireAdministrator blocks a non-elevated launch outright, so this is
        # reported rather than thrown: the artefact itself is still valid.
        Write-Warning "--selftest skipped: this shell is not elevated, and the executable demands administrator."
    }
    else {
        $report = Join-Path $env:TEMP "liquid-glass-selftest.txt"
        $proc = Start-Process -FilePath $exe -ArgumentList "--selftest", $report -PassThru -Wait
        if ($proc.ExitCode -ne 0) { throw "--selftest exited with $($proc.ExitCode)" }
        if (-not (Test-Path $report)) { throw "--selftest produced no report" }
        Get-Content $report | Where-Object { $_ -match '^(admin|sensors_ok|pawnio|cpu_temp|cpu_fan|board_temp|gpu_temp)' }
    }
}
