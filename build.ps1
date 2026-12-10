# Builds the single-file release executable.
#
# Two things here are not optional:
#   * "dotnet clean" first - the requested execution level is baked into the
#     apphost, and publish silently reuses the cached apphost in obj/. Skipping
#     the clean is how the app once shipped as asInvoker while the manifest said
#     requireAdministrator, which made the CPU temperature read as "--".
#   * the manifest check - verifies the string actually landed in the binary.
param(
    [string]$Configuration = "Release",
    [string]$Output = (Join-Path $PSScriptRoot "dist"),
    [string]$Dotnet = ""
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

Get-Process LiquidGlassMon -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 400

& $Dotnet clean $project -c $Configuration -v q --nologo
if ($LASTEXITCODE -ne 0) { throw "dotnet clean failed" }

& $Dotnet publish $project -c $Configuration -r win-x64 -o $Output -v q --nologo
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }

$bytes = (Get-Item $exe).Length
Write-Host ("exe: {0} ({1:N2} MB)" -f $exe, ($bytes / 1MB))

$latin1 = [System.Text.Encoding]::GetEncoding(28591)
$raw = $latin1.GetString([System.IO.File]::ReadAllBytes($exe))
if ($raw -notmatch 'requireAdministrator') {
    throw "manifest check failed: requireAdministrator is missing from the executable"
}
Write-Host "manifest: requireAdministrator OK"

$hash = (Get-FileHash $exe -Algorithm SHA256).Hash.ToLower()
Write-Host "sha256: $hash"
