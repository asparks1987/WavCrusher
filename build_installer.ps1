#requires -Version 5.1

[CmdletBinding()]
param(
    [string]$ProductVersion,
    [string]$Configuration,
    [string]$ProjectPath,
    [string]$OutputPath,
    [string]$InstallerOutputPath,
    [switch]$NoRestore
)

$ErrorActionPreference = 'Stop'

# Use the shared WiX builder so the MSI keeps the MIT agreement, install-folder
# picker, desktop shortcut, and release version prompt in sync.
& (Join-Path $PSScriptRoot 'buildwavcrusher.ps1') @PSBoundParameters
