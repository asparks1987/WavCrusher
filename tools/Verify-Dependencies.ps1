#requires -Version 5.1

$ErrorActionPreference = 'Stop'

$root = Join-Path (Split-Path -Parent $PSScriptRoot) 'third_party\wavpack'
$metadata = Get-Content -LiteralPath (Join-Path $root 'dependency.json') -Raw | ConvertFrom-Json

foreach ($name in @('wavpack.exe', 'wvunpack.exe')) {
    $records = @($metadata.tools | Where-Object { $_.name -ceq $name })
    if ($records.Count -ne 1) {
        throw "Expected one pinned metadata record for $name."
    }

    $expected = $records[0]
    $file = Get-Item -LiteralPath (Join-Path (Join-Path $root 'win-x64') $name)
    if ($file.Length -ne $expected.sizeBytes) {
        throw "Size check failed for bundled $name."
    }
    $actual = Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256
    if ($actual.Hash -ne $expected.sha256.hex) {
        throw "SHA-256 check failed for bundled $name."
    }

    Write-Host "Verified $name ($($metadata.version))."
}
