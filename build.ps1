# Builds RE4R_SkinPacker.exe with the C# compiler included in .NET Framework 4.x.
# Usage: powershell -ExecutionPolicy Bypass -File .\build.ps1 [-Run]
param([switch]$Run)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path -LiteralPath $csc)) {
    throw 'Could not find csc.exe (.NET Framework 4.x is required).'
}

$out = Join-Path $root 'RE4R_SkinPacker.exe'
$args = @(
    '/nologo', '/target:winexe', '/optimize+', '/codepage:65001',
    ('/out:' + $out),
    '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll',
    '/r:System.Windows.Forms.dll', '/r:System.IO.Compression.dll', '/r:System.IO.Compression.FileSystem.dll',
    (Join-Path $root 'src\Core.cs'), (Join-Path $root 'src\Program.cs')
)
& $csc @args
if ($LASTEXITCODE -ne 0) { throw ('Build failed with exit code ' + $LASTEXITCODE) }
Write-Host ('Built: ' + $out)
if (-not (Test-Path -LiteralPath (Join-Path $root 'tools\texconv.exe'))) {
    Write-Warning 'tools\texconv.exe is missing. Place texconv.exe (Microsoft DirectXTex) in tools\.'
}
if ($Run) { & $out }
