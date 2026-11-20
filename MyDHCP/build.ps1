# Builds MyDHCP.exe with the C# compiler that is part of Windows (.NET Framework 4.x).
# No Visual Studio or .NET SDK is needed.
#   .\build.ps1                 -> ..\bin\MyDHCP.exe
#   .\build.ps1 -Out C:\Tools   -> C:\Tools\MyDHCP.exe
param([string]$Out = (Join-Path $PSScriptRoot "..\bin"))

$ErrorActionPreference = "Stop"
$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { throw "C# compiler not found at $csc. .NET Framework 4.x is included with Windows 10 and 11." }
New-Item -ItemType Directory -Force $Out | Out-Null
$exe = Join-Path (Resolve-Path $Out) "MyDHCP.exe"

& $csc /nologo /optimize /utf8output /codepage:65001 /target:winexe `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Management.dll `
    "/out:$exe" "$PSScriptRoot\src\MyDHCP.cs" "$PSScriptRoot\src\MyDHCP.Gui.cs"
if ($LASTEXITCODE -ne 0) { throw "MyDHCP build failed." }
Write-Host "Built $exe"
