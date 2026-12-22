[CmdletBinding()]
param([switch]$Test)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'The Windows x64 .NET Framework 4.x C# compiler is required.'
}

Push-Location -LiteralPath $PSScriptRoot
try {
    $options = @(
        '/nologo', '/platform:x64', '/optimize+', '/codepage:65001', '/langversion:5',
        '/reference:System.dll', '/reference:System.Core.dll', '/reference:System.Drawing.dll',
        '/reference:System.Windows.Forms.dll', '/reference:System.Management.dll'
    )
    $sources = @('WiredTray.cs', 'Adapters.cs')
    New-Item -ItemType Directory -Path dist -Force | Out-Null
    & $compiler @options /target:winexe /out:dist\WiredTray.exe @sources
    if ($LASTEXITCODE -ne 0) { throw 'WiredTray compilation failed.' }

    if ($Test) {
        New-Item -ItemType Directory -Path build -Force | Out-Null
        & $compiler @options /target:exe /main:Tests /out:build\Tests.exe @sources tests\Tests.cs
        if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed.' }
        & .\build\Tests.exe
        if ($LASTEXITCODE -ne 0) { throw "Tests failed with exit code $LASTEXITCODE." }
    }

    $hash = (Get-FileHash -Algorithm SHA256 -LiteralPath dist\WiredTray.exe).Hash.ToLowerInvariant()
    Set-Content -LiteralPath dist\SHA256SUMS.txt -Value "$hash  WiredTray.exe" -Encoding ASCII
    Write-Host "Built dist\WiredTray.exe ($hash)"
}
finally {
    Pop-Location
}
