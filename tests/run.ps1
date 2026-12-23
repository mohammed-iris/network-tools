# Builds and runs the tests with the C# compiler that is part of Windows.
#   powershell -ExecutionPolicy Bypass -File .\tests\run.ps1
$ErrorActionPreference = "Stop"
Set-Location (Join-Path $PSScriptRoot "..")
$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$out = Join-Path ([IO.Path]::GetTempPath()) "network-tools-tests"
New-Item -ItemType Directory -Force $out | Out-Null
$common = "/nologo", "/utf8output", "/codepage:65001", "/nowarn:0067,0219,0169,0649", "/main:Tests",
          "/r:System.Windows.Forms.dll", "/r:System.Drawing.dll", "/r:System.Management.dll"
& $csc $common /define:DHCP "/out:$out\dhcp.exe" tests\Tests.cs MyDHCP\src\MyDHCP.cs MyDHCP\src\MyDHCP.Gui.cs
if ($LASTEXITCODE -ne 0) { throw "The MyDHCP tests did not build." }
& $csc $common "/out:$out\mcast.exe" tests\Tests.cs McastScope\src\McastScope.Engine.cs McastScope\src\McastScope.Ui.cs
if ($LASTEXITCODE -ne 0) { throw "The McastScope tests did not build." }
$failed = $false
& "$out\dhcp.exe"; if ($LASTEXITCODE -ne 0) { $failed = $true }
& "$out\mcast.exe"; if ($LASTEXITCODE -ne 0) { $failed = $true }
if ($failed) { throw "Tests failed." }
