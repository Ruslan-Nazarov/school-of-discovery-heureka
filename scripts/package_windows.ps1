$ErrorActionPreference = "Stop"
if (-not $env:DOTNET_ROOT -and (Test-Path "$env:USERPROFILE\.dotnet")) {
  $env:DOTNET_ROOT = "$env:USERPROFILE\.dotnet"
}
if ($env:DOTNET_ROOT -and (Test-Path $env:DOTNET_ROOT)) {
  $env:PATH = "$env:DOTNET_ROOT;$env:PATH"
}
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

Write-Host "=== 1. Restore & Test ==="
dotnet restore Discovery.sln -r win-x64 --source "$env:USERPROFILE\.nuget\packages"
dotnet test Discovery.sln -c Release --no-restore
if ($LASTEXITCODE -ne 0) { throw "dotnet test failed" }

Write-Host "=== 2. Publish Self-Contained Portable Windows x64 ==="
$portableDir = "$root\dist\portable\SchoolOfDiscovery"
Remove-Item "$root\dist" -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $portableDir | Out-Null

dotnet publish src\Discovery.Desktop\Discovery.Desktop.csproj -c Release -r win-x64 --self-contained true --no-restore -o $portableDir
if ($LASTEXITCODE -ne 0) { throw "Portable publish failed" }

Copy-Item "$root\THIRD_PARTY_NOTICES.md" "$portableDir\THIRD_PARTY_NOTICES.md"
Copy-Item "$root\SBOM.json" "$portableDir\SBOM.json"

$portableZip = "$root\dist\Discovery-Portable-win-x64.zip"
Compress-Archive -Path "$portableDir\*" -DestinationPath $portableZip -Force

Write-Host "=== 3. Build Native Windows Installer (DiscoverySetup.exe) ==="
Copy-Item $portableZip "$root\src\Discovery.Installer\payload.zip" -Force
$installerDir = "$root\dist\installer"
New-Item -ItemType Directory -Force -Path $installerDir | Out-Null

dotnet publish src\Discovery.Installer\Discovery.Installer.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true --no-restore -o $installerDir
if ($LASTEXITCODE -ne 0) { throw "Installer publish failed" }

Write-Host "=== 4. On-Device Verification (--verify-all: 11 screens + 24 experiments) ==="
$qaDir = "$root\dist\qa_evidence"
$pVerify = Start-Process -FilePath "$portableDir\Discovery.Desktop.exe" -ArgumentList "--verify-all `"$qaDir`"" -Wait -NoNewWindow -PassThru
if ($pVerify.ExitCode -ne 0) { throw "--verify-all failed with exit code $($pVerify.ExitCode)" }

Write-Host "=== 5. Installer Silent Install + Smoke Launch + Uninstall Preserving User Data ==="
$smokeInstall = "$root\dist\installed_smoke"
$pInstall = Start-Process -FilePath "$installerDir\DiscoverySetup.exe" -ArgumentList "--silent --install-dir `"$smokeInstall`"" -Wait -NoNewWindow -PassThru
if ($pInstall.ExitCode -ne 0) { throw "Silent install failed with exit code $($pInstall.ExitCode)" }

$pSmoke = Start-Process -FilePath "$smokeInstall\Discovery.Desktop.exe" -ArgumentList "--smoke-exit" -Wait -NoNewWindow -PassThru
if ($pSmoke.ExitCode -ne 0) { throw "Installed app smoke launch failed with exit code $($pSmoke.ExitCode)" }

$userDataMarker = "$env:APPDATA\SchoolOfDiscovery\user_preservation_marker.txt"
New-Item -ItemType Directory -Force -Path "$env:APPDATA\SchoolOfDiscovery" | Out-Null
Set-Content -Path $userDataMarker -Value "preserve_me"

$pUninstall = Start-Process -FilePath "$installerDir\DiscoverySetup.exe" -ArgumentList "--uninstall --install-dir `"$smokeInstall`"" -Wait -NoNewWindow -PassThru
if ($pUninstall.ExitCode -ne 0) { throw "Uninstall failed with exit code $($pUninstall.ExitCode)" }
if (-not (Test-Path $userDataMarker)) { throw "Uninstall removed user data!" }
Remove-Item $userDataMarker -Force

Write-Host "=== 6. SHA-256 Checksums ==="
Get-FileHash "$portableDir\Discovery.Desktop.exe", $portableZip, "$installerDir\DiscoverySetup.exe" -Algorithm SHA256 | Format-Table -AutoSize
