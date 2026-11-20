# Builds McastScope.exe with the C# compiler that is part of Windows (.NET Framework 4.x).
# No Visual Studio or .NET SDK is needed. Packet capture at run time needs Npcap (https://npcap.com).
#   .\build.ps1                 -> ..\bin\McastScope.exe
#   .\build.ps1 -Out C:\Tools   -> C:\Tools\McastScope.exe
param([string]$Out = (Join-Path $PSScriptRoot "..\bin"))

$ErrorActionPreference = "Stop"
$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { throw "C# compiler not found at $csc. .NET Framework 4.x is included with Windows 10 and 11." }
New-Item -ItemType Directory -Force $Out | Out-Null
$exe = Join-Path (Resolve-Path $Out) "McastScope.exe"

# x64 because it loads the 64-bit Npcap wpcap.dll
& $csc /nologo /optimize /utf8output /codepage:65001 /target:winexe /platform:x64 `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Management.dll `
    "/out:$exe" "$PSScriptRoot\src\McastScope.Engine.cs" "$PSScriptRoot\src\McastScope.Ui.cs"
if ($LASTEXITCODE -ne 0) { throw "McastScope build failed." }
Write-Host "Built $exe"
