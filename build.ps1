# Builds both tools into .\bin using only what ships with Windows.
#   powershell -ExecutionPolicy Bypass -File .\build.ps1
$ErrorActionPreference = "Stop"
& (Join-Path $PSScriptRoot "MyDHCP\build.ps1")
& (Join-Path $PSScriptRoot "McastScope\build.ps1")
