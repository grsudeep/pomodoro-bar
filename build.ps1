<#
.SYNOPSIS
    Builds dist\PomodoroBar-Setup.exe (the one file end users download) using the C# compiler that ships with Windows.
    No SDK or Visual Studio needed.
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File build.ps1
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$dist = Join-Path $root 'dist'
$src  = Join-Path $root 'src'
$ico  = Join-Path $root 'assets\app.ico'
$csc  = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "C# compiler not found at $csc" }
New-Item -ItemType Directory -Force $dist | Out-Null

$common = @('/nologo', '/optimize+', '/debug-', '/codepage:65001', "/win32icon:$ico", "/win32manifest:$src\app.manifest",
            '/reference:System.Windows.Forms.dll', '/reference:System.Drawing.dll')

# 1. the app
& $csc /target:winexe @common "/out:$dist\PomodoroBar.exe" "$src\Program.cs" "$src\Install.cs"
if ($LASTEXITCODE -ne 0) { throw 'App build failed' }

# 2. the setup program, with the app embedded inside it
& $csc /target:winexe @common "/out:$dist\PomodoroBar-Setup.exe" "/resource:$dist\PomodoroBar.exe,PomodoroBar.exe" "$src\Setup.cs" "$src\Install.cs"
if ($LASTEXITCODE -ne 0) { throw 'Setup build failed' }

Write-Host "Built $dist\PomodoroBar-Setup.exe  <- upload this file to a GitHub Release"
