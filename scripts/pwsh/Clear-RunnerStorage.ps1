# ----------------------------------------------------------------------------------
# Copyright (c) 2026 Sailesh Bellamkonda.
# Licensed under the MIT License. See LICENSE file in the project root for full license information.
# ----------------------------------------------------------------------------------

<#
.SYNOPSIS
	Runner storage: removes preinstalled SDKs of a GitHub-hosted runner (Linux, Windows or macOS) that no job of this
	repository uses.

.DESCRIPTION
	The composite action .github/actions/clean-storage runs this, on Linux and macOS with sudo, because the directories
	belong to root. It removes the Java SDKs (every JAVA_HOME_<version>_<architecture> of the image), the Android SDK
	(ANDROID_HOME) and, on Linux, the Swift toolchain (/usr/share/swift). It prints the free space before and after. A
	directory that the image does not have is skipped.

	It deletes SDKs, so it refuses to run outside GitHub Actions (GITHUB_ACTIONS is not 'true'): a developer machine can
	set ANDROID_HOME too.

	EXIT CODE
	0 when the directories are gone or were never there; 1 outside GitHub Actions or when a removal fails.

.PARAMETER Toolchains
	Also removes the CodeQL bundle of the tool cache and, on Linux, GHC. For the jobs that need the most space; a CodeQL
	job must not pass it.

.EXAMPLE
	sudo --preserve-env=GITHUB_ACTIONS,ANDROID_HOME pwsh -NoProfile -File ./scripts/pwsh/Clear-RunnerStorage.ps1
#>
[CmdletBinding()]
param(
	[switch]$Toolchains
)

$ErrorActionPreference = 'Stop'

if ($env:GITHUB_ACTIONS -ne 'true') {
	Write-Error 'Clear-RunnerStorage.ps1 deletes SDK directories and runs only on a GitHub Actions runner.'
	exit 1
}

function Write-FreeSpace([string]$Label) {
	$drive = [System.IO.DriveInfo]::new((Get-Location).Path)
	Write-Host ('{0}: {1:N1} GB free of {2:N1} GB' -f $Label, ($drive.AvailableFreeSpace / 1GB), ($drive.TotalSize / 1GB))
}

$targets = [ordered]@{}
foreach ($java in Get-ChildItem env: | Where-Object Name -Match '^JAVA_HOME_\d+_(X64|ARM64)$' | Sort-Object Name) {
	$targets["Java SDK ($($java.Name))"] = $java.Value
}
$targets['Android SDK'] = $env:ANDROID_HOME
if ($IsLinux) {
	$targets['Swift SDK'] = '/usr/share/swift'
}
if ($Toolchains) {
	if ($env:RUNNER_TOOL_CACHE) {
		$targets['CodeQL bundle'] = Join-Path $env:RUNNER_TOOL_CACHE 'CodeQL'
	}
	if ($IsLinux) {
		$targets['GHC'] = '/opt/ghc'
	}
}

Write-FreeSpace 'Before'
foreach ($target in $targets.GetEnumerator()) {
	if (-not [string]::IsNullOrEmpty($target.Value) -and (Test-Path -LiteralPath $target.Value)) {
		Write-Host "Removing $($target.Key): $($target.Value)"
		Remove-Item -LiteralPath $target.Value -Recurse -Force
	}
}
Write-FreeSpace 'After'
