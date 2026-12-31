[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path -Parent $PSScriptRoot
Push-Location -LiteralPath $root
try {
    & (Join-Path $PSScriptRoot 'build.ps1') -Test
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $filename = 'SessionGauge-0.1.0-rc.1-win-x64.zip'
    $dest = Join-Path (Join-Path $root 'dist') $filename
    $temp = $dest + '.' + [Guid]::NewGuid().ToString('N') + '.tmp'
    $members = [ordered]@{
        'SessionGauge.exe'='dist\SessionGauge.exe'
        'START-HERE.txt'='docs\START-HERE.txt'
        'LICENSE.txt'='LICENSE'
        'Zstandard-LICENSE.txt'='third_party\zstd\LICENSE'
    }
    $zip = [IO.Compression.ZipFile]::Open($temp,[IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($name in $members.Keys) {
            $source = Join-Path $root $members[$name]
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$source,$name)
        }
    } finally { $zip.Dispose() }
    if ([IO.File]::Exists($dest)) { [IO.File]::Replace($temp,$dest,[System.Management.Automation.Language.NullString]::Value) } else { [IO.File]::Move($temp,$dest) }
    $digest = (Get-FileHash -LiteralPath $dest -Algorithm SHA256).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText($dest+'.sha256',$digest+'  '+$filename+[Environment]::NewLine,[Text.Encoding]::ASCII)
    Write-Output $dest
} finally { Pop-Location }
