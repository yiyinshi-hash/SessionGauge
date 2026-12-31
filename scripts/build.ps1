[CmdletBinding()]
param([switch]$Test,[switch]$Screenshots)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw 'Requires Windows x64 with .NET Framework 4.8.' }
Push-Location -LiteralPath $root
try {
    $zstd = Join-Path $root 'third_party\zstd\libzstd.dll'
    $expected='B13D4F30B93C96823473D742DDA0075F7334CBA03A40C33D8A7DC282E37B1500'
    if ((Get-FileHash -LiteralPath $zstd -Algorithm SHA256).Hash -ne $expected) { throw 'Unexpected decoder. Verify third_party/zstd.' }
    $src = @(Get-ChildItem -LiteralPath 'src' -Filter '*.cs' -File | Sort-Object Name | ForEach-Object {$_.FullName})
    $opts = @('/nologo','/target:winexe','/platform:x64','/optimize+','/warnaserror+','/codepage:65001',
              '/reference:System.Drawing.dll','/reference:System.Windows.Forms.dll','/win32icon:src\meter.ico',"/resource:$zstd,zstd.x64")
    [void][System.IO.Directory]::CreateDirectory((Join-Path $root 'dist'))
    & $compiler @opts /out:dist\SessionGauge.exe @src
    if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
    if ($Test -or $Screenshots) {
        $tests = @(Get-ChildItem -LiteralPath 'tests' -Filter '*.cs' -File | Sort-Object Name | ForEach-Object {$_.FullName})
        $testOpts = @($opts | Where-Object {$_ -ne '/target:winexe'})
        & $compiler @testOpts /target:exe /main:Suite /out:dist\Suite.exe @src @tests
        if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed.' }
        if ($Screenshots) { & .\dist\Suite.exe -screens } else { & .\dist\Suite.exe }
        if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
    }
    Write-Output 'Built dist\SessionGauge.exe'
} finally { Pop-Location }
