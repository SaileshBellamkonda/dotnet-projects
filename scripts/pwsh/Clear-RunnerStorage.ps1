# ----------------------------------------------------------------------------------
# Copyright (c) 2026 Sailesh Bellamkonda.
# Licensed under the MIT License. See LICENSE file in the project root for full license information.
# ----------------------------------------------------------------------------------

<#
.SYNOPSIS
	Runner storage: removes preinstalled SDKs of a GitHub-hosted Linux runner that no job of this repository uses.

.DESCRIPTION
	The composite action .github/actions/clean-storage runs this with sudo, because the directories belong to root. It
	removes the Java SDKs (JAVA_HOME_11_X64, _17_, _21_ and _25_), the Android SDK (ANDROID_HOME) and the Swift toolchain
	(/usr/share/swift), and prints the size of each before removing it. A directory that the image does not have is skipped.

	It deletes SDKs, so it refuses to run on an operating system other than Linux, whose runner image these directories
	belong to, and outside GitHub Actions (GITHUB_ACTIONS is not 'true'): a developer machine can set ANDROID_HOME too.

	EXIT CODE
	0 when the directories are gone or were never there; 1 on another operating system, outside GitHub Actions or when a
	removal fails.

.EXAMPLE
	sudo --preserve-env=GITHUB_ACTIONS pwsh -NoProfile -File ./scripts/pwsh/Clear-RunnerStorage.ps1
#>

$ErrorActionPreference = 'Stop'

if (-not $IsLinux) {
	Write-Error 'Clear-RunnerStorage.ps1 removes directories of the GitHub-hosted Linux runner image and runs only on Linux.'
	exit 1
}

if ($env:GITHUB_ACTIONS -ne 'true') {
	Write-Error 'Clear-RunnerStorage.ps1 deletes SDK directories and runs only on a GitHub Actions runner.'
	exit 1
}

$targets = [ordered]@{
	'Java 11 SDK' = $env:JAVA_HOME_11_X64
	'Java 17 SDK' = $env:JAVA_HOME_17_X64
	'Java 21 SDK' = $env:JAVA_HOME_21_X64
	'Java 25 SDK' = $env:JAVA_HOME_25_X64
	'Android SDK' = $env:ANDROID_HOME
	'Swift SDK' = '/usr/share/swift'
}

foreach ($target in $targets.GetEnumerator()) {
	if (-not [string]::IsNullOrEmpty($target.Value) -and (Test-Path -LiteralPath $target.Value)) {
		Write-Host "Cleaning $($target.Key) directory..."
		du -sh $target.Value
		Remove-Item -LiteralPath $target.Value -Recurse -Force
	}
}
