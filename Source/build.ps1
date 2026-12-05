# Builds Metadata.icons.exe into ..\release\unsigned (or ..\release\signed\<version> with -Sign): first the launcher (DeviceMetadataWizardFix.exe,
# which the fix puts in the wizard's folder), then the app with the launcher embedded.
# Needs a C# compiler (Roslyn's csc.exe; set $env:CSC, or the portable one in %USERPROFILE%\wcu-tools is used)
# and the .NET Framework 4.8 reference assemblies (NuGet package Microsoft.NETFramework.ReferenceAssemblies.net48).
# The exe runs on the .NET Framework 4.8 that comes with Windows 10 and 11.
# -Sign signs both exes with the code-signing certificate (thumbprint below), which must be available
# (for a cloud certificate: logged in to its desktop app).
param([switch]$Sign)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$thumb = '37D93907D31141625DE81027CDAAC9AECBCBDF33'

$csc = $env:CSC
if (-not $csc) { $csc = Join-Path $env:USERPROFILE 'wcu-tools\roslyn\tasks\net472\csc.exe' }
if (-not (Test-Path $csc)) { throw "csc.exe not found: set `$env:CSC to Roslyn's csc.exe" }
$ref = Join-Path $env:USERPROFILE '.nuget\packages\microsoft.netframework.referenceassemblies.net48\1.0.3\build\.NETFramework\v4.8'
if (-not (Test-Path $ref)) { throw "Reference assemblies not found in $ref" }

$common = @('/nologo', '/noconfig', '/nostdlib+', '/optimize+', '/langversion:latest', '/deterministic+', '/debug-',
    '/platform:anycpu', '/target:winexe', '/utf8output', '/warnaserror-', '/nowarn:649', "/win32icon:app.ico",
    "/reference:$ref\mscorlib.dll", "/reference:$ref\System.dll", "/reference:$ref\System.Core.dll")

function Invoke-Csc([string[]]$CscArgs) {
    & $csc @CscArgs
    if ($LASTEXITCODE -ne 0) { throw "csc failed (exit $LASTEXITCODE)" }
}

function Set-Signature([string]$File) {
    $cert = Get-Item "Cert:\CurrentUser\My\$thumb"
    $sig = Set-AuthenticodeSignature -FilePath $File -Certificate $cert -HashAlgorithm SHA256 -TimestampServer 'http://time.certum.pl' -IncludeChain All
    if ($sig.Status -ne 'Valid') { throw "signing $File failed: $($sig.StatusMessage)" }
}

New-Item -ItemType Directory -Force obj | Out-Null
$launcher = Join-Path $PSScriptRoot 'obj\launcher.exe'
# The launcher calls the wizard's public API, so it is built against the wizard (Microsoft's, not part of
# this repo: install the Device Metadata Authoring Wizard, or set $env:WIZARD_EXE to its DeviceMetadataWizard.exe).
$wizard = $env:WIZARD_EXE
if (-not $wizard) { $wizard = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Corporation\Microsoft Devices and Printers Metadata Authoring Wizard\DeviceMetadataWizard.exe' }
if (-not (Test-Path $wizard)) { throw "DeviceMetadataWizard.exe not found: install the wizard or set `$env:WIZARD_EXE" }
Invoke-Csc ($common + @("/out:$launcher", "/reference:$ref\System.Windows.Forms.dll", "/reference:$ref\System.Drawing.dll", "/reference:$wizard") + (Get-ChildItem Launcher\*.cs).FullName)
if ($Sign) { Set-Signature $launcher }  # signed before it's embedded, so the copy the fix installs is signed too

$version = ([regex]::Match((Get-Content App\AssemblyInfo.cs -Raw), 'AssemblyVersion\("(\d+\.\d+)').Groups[1].Value)
$rel = Join-Path (Split-Path $PSScriptRoot -Parent) $(if ($Sign) { "release\signed\$version" } else { 'release\unsigned' })
New-Item -ItemType Directory -Force $rel | Out-Null
$out = Join-Path $rel 'Metadata.icons.exe'
$wpf = 'PresentationFramework', 'PresentationCore', 'WindowsBase', 'System.Xaml', 'System.Drawing', 'System.Web.Extensions' | ForEach-Object { "/reference:$ref\$_.dll" }
Invoke-Csc ($common + @("/out:$out", '/win32manifest:app.manifest', "/resource:$launcher,launcher.exe", "/resource:app.ico,app.ico", "/resource:upscale.bin,upscale.bin", '/unsafe+') + $wpf + (Get-ChildItem App\*.cs).FullName)
if ($Sign) { Set-Signature $out }
Get-Item $out | ForEach-Object { '{0}  {1:N0} KB  SHA-256 {2}' -f $_.FullName, ($_.Length / 1KB), (Get-FileHash $_.FullName).Hash.ToLower() }
