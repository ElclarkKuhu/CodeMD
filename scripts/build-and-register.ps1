<#
.SYNOPSIS
    Builds CodeMD v2 (Core, Native AOT CLI, WinUI 3 App, C++20 Shell DLL),
    creates a dev-signed MSIX Sparse Package, and registers it on Windows 11.
#>
[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [switch]$SkipRegister
)

$ErrorActionPreference = "Stop"
$RepoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
$DistDir  = Join-Path $RepoRoot "dist\$Configuration"
New-Item -ItemType Directory -Force -Path $DistDir | Out-Null

Write-Host "==> 1. Running unit tests (CodeMD.Core.Tests)..." -ForegroundColor Cyan
dotnet test (Join-Path $RepoRoot "tests\CodeMD.Core.Tests\CodeMD.Core.Tests.csproj") -c $Configuration

Write-Host "==> 2. Publishing Native AOT CLI (codemd.exe)..." -ForegroundColor Cyan
dotnet publish (Join-Path $RepoRoot "src\CodeMD.Cli\CodeMD.Cli.csproj") `
    -c $Configuration -r win-x64 -o $DistDir

Write-Host "==> 3. Building WinUI 3 Quick Picker (CodeMD.App.exe)..." -ForegroundColor Cyan
dotnet publish (Join-Path $RepoRoot "src\CodeMD.App\CodeMD.App.csproj") `
    -c $Configuration -r win-x64 -p:Platform=x64 -o $DistDir

Write-Host "==> 4. Building C++20 Explorer Shell Extension (CodeMD.Shell.dll)..." -ForegroundColor Cyan
$msbuild = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" `
    -latest -requires Microsoft.Component.MSBuild -find "MSBuild\**\Bin\MSBuild.exe" | Select-Object -First 1
if (-not $msbuild) {
    throw "MSBuild.exe not found. Install Visual Studio Build Tools with C++ Desktop workload."
}
& $msbuild (Join-Path $RepoRoot "src\CodeMD.Shell\CodeMD.Shell.vcxproj") `
    /p:Configuration=$Configuration /p:Platform=x64 /m
Copy-Item (Join-Path $RepoRoot "src\CodeMD.Shell\x64\$Configuration\CodeMD.Shell.dll") $DistDir -Force

if ($SkipRegister) {
    Write-Host "Build complete at $DistDir (registration skipped)." -ForegroundColor Green
    exit 0
}

Write-Host "==> 5. Packaging & registering MSIX Sparse Package..." -ForegroundColor Cyan
$SparseSrc = Join-Path $RepoRoot "packaging\SparsePackage"
$MsixPath  = Join-Path $DistDir "CodeMD.Sparse.msix"

makeappx.exe pack /d $SparseSrc /p $MsixPath /nv /o

# Create/reuse a local self-signed dev certificate for Windows 11 Sparse Package registration
$cert = Get-ChildItem Cert:\CurrentUser\My | Where-Object { $_.Subject -eq "CN=CodeMDDev" } | Select-Object -First 1
if (-not $cert) {
    $cert = New-SelfSignedCertificate -Type Custom -Subject "CN=CodeMDDev" `
        -KeyUsage DigitalSignature -FriendlyName "CodeMD Dev Cert" `
        -CertStoreLocation "Cert:\CurrentUser\My" `
        -TextExtension @("2.5.29.37={text}1.3.6.1.5.5.7.3.3", "2.5.29.19={text}")
}
signtool.exe sign /fd SHA256 /sha1 $cert.Thumbprint $MsixPath

Add-AppxPackage -Path $MsixPath -ExternalLocation $DistDir
Write-Host "CodeMD v2 built and registered! Right-click any folder in Explorer to see the CodeMD menu." -ForegroundColor Green
