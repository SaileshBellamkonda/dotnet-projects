# ----------------------------------------------------------------------------------
# Copyright (c) 2026 Sailesh Bellamkonda.
# Licensed under the MIT License. See LICENSE file in the project root for full license information.
# ----------------------------------------------------------------------------------

<#
.SYNOPSIS
	Runs the SSH tests that need SYSTEM (trait Category=WindowsSystem) as SYSTEM through a one-off scheduled task. A skipped test is a failure.

.DESCRIPTION
	For a throwaway Windows machine, such as a CI runner: it registers a scheduled task that runs as SYSTEM, which needs an elevated shell. Do not run it on a machine
	that matters.

	Some tests make local accounts, with passwords made when they run, and change the lockout policy. They do so only on a GitHub hosted runner (GITHUB_ACTIONS true and
	RUNNER_ENVIRONMENT github-hosted) and fail elsewhere. They remove the accounts and restore the policy; there the script does the same again after the tests, so that
	a test run that was ended leaves neither behind.

	Each test project is published self-contained into a new folder under -WorkFolder, whose list grants SYSTEM and the administrators everything and LocalService,
	NetworkService and the users reading only, which is what the server demands of its own files before it starts; the test accounts that log in have to read the
	programs their processes run. Programs a project names in its aot-probes.txt, one project a line, are published compiled ahead of time into probe-aot beside its
	tests. The task runs the published tests with
	--filter-trait Category=WindowsSystem --fail-skips on --minimum-expected-tests 1; its output is written to a log, which this script prints. The task and the
	folder are removed afterwards.

	EXIT CODE
	0 when every project ran at least one test and none failed or was skipped.

.PARAMETER Project
	Test project files, relative to the repository root. Default: every project under test/ssh with a test of the trait Category=WindowsSystem.

.PARAMETER Filter
	A test class filter (--filter-class), for example *Token*.

.PARAMETER WorkFolder
	Where the published tests are put. It must not exist; it is made, and removed afterwards. Default: <system drive>\goldbull-ssh-system-tests.

.PARAMETER Minutes
	The longest time the tests of one project may run.

.EXAMPLE
	./scripts/pwsh/Invoke-SshSystemTests.ps1
#>

#Requires -Version 7.0

[CmdletBinding()]
param(
	[string[]]$Project,
	[string]$Filter,
	[string]$WorkFolder = "$env:SystemDrive\goldbull-ssh-system-tests",
	[int]$Minutes = 20
)

$ErrorActionPreference = 'Stop'

if (-not $IsWindows) {
	throw 'The SYSTEM tests run on Windows.'
}

$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path

if (-not $Project) {
	$Project = @(
		Get-ChildItem (Join-Path $root 'test/ssh') -Recurse -Filter '*.Tests.csproj' | Where-Object {
			Get-ChildItem $_.DirectoryName -Recurse -Filter '*.cs' |
				Where-Object FullName -NotMatch '[\\/](bin|obj)[\\/]' |
				Select-String -SimpleMatch 'Trait("Category", "WindowsSystem")' -List
		} | ForEach-Object { [IO.Path]::GetRelativePath($root, $_.FullName).Replace('\', '/') }
	)
}

if (-not $Project) {
	throw 'No test project under test/ssh has a test of the trait Category=WindowsSystem.'
}

# Accounts are made, and cleaned up, on a machine that is thrown away only.
$disposable = $env:GITHUB_ACTIONS -eq 'true' -and $env:RUNNER_ENVIRONMENT -eq 'github-hosted'

# The lockout settings as secedit writes them, whose names do not depend on the language of the system.
function Get-LockoutPolicy {
	$file = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N') + '.inf')

	try {
		secedit /export /areas SECURITYPOLICY /cfg $file /quiet | Out-Null
		if ($LASTEXITCODE -ne 0) { throw 'The security policy could not be read.' }
		$values = @{}
		Get-Content $file | ForEach-Object { if ($_ -match '^(LockoutBadCount|ResetLockoutCount|LockoutDuration)\s*=\s*(-?\d+)') { $values[$Matches[1]] = [int]$Matches[2] } }
		return $values
	}
	finally {
		Remove-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue
	}
}

function Restore-Machine([hashtable]$Lockout) {
	foreach ($account in @(Get-LocalUser | Where-Object Name -CMatch '^gbssh[0-9A-F]{8}$')) {
		Write-Host "Removing the test account $($account.Name), which a test left behind."
		Get-CimInstance Win32_UserProfile | Where-Object SID -EQ $account.SID.Value | Remove-CimInstance -ErrorAction SilentlyContinue
		Remove-LocalUser -SID $account.SID
	}

	if ($Lockout['LockoutBadCount'] -gt 0) {
		$duration = if ($Lockout['LockoutDuration'] -lt 0) { 0 } else { $Lockout['LockoutDuration'] }
		net.exe accounts "/lockoutthreshold:$($Lockout['LockoutBadCount'])" "/lockoutduration:$duration" "/lockoutwindow:$($Lockout['ResetLockoutCount'])" | Out-Null
	}
	else {
		net.exe accounts /lockoutthreshold:0 | Out-Null
	}

	if ($LASTEXITCODE -ne 0) { throw 'The lockout policy could not be restored.' }
}

$rid = [System.Runtime.InteropServices.RuntimeInformation]::RuntimeIdentifier
$work = Join-Path $WorkFolder ([guid]::NewGuid().ToString('N'))
$failed = @()

# A folder that is there already may be anybody's, and the task runs a script out of it as SYSTEM. New-Item fails when somebody makes it meanwhile.
if (Test-Path -LiteralPath $WorkFolder) {
	throw "The work folder '$WorkFolder' exists. Remove it or give another one."
}

New-Item -ItemType Directory -Path $WorkFolder | Out-Null
$lockout = if ($disposable) { Get-LockoutPolicy } else { $null }

try {
	# SYSTEM, Administrators, LocalService, NetworkService and Users, and nothing inherited from the drive, whose folders every user may change. On the work folder itself,
	# since the server also looks at the folders above its files.
	icacls $WorkFolder /inheritance:r /grant:r '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' '*S-1-5-19:(OI)(CI)RX' '*S-1-5-20:(OI)(CI)RX' '*S-1-5-32-545:(OI)(CI)RX' /Q | Out-Null
	if ($LASTEXITCODE -ne 0) { throw 'The rights of the work folder could not be set.' }
	icacls $WorkFolder /setowner '*S-1-5-32-544' /Q | Out-Null
	if ($LASTEXITCODE -ne 0) { throw 'The owner of the work folder could not be set.' }
	if (Get-ChildItem -LiteralPath $WorkFolder -Force) { throw 'Something was put into the work folder before it was closed to others.' }
	New-Item -ItemType Directory -Path $work | Out-Null

	foreach ($item in $Project) {
		$name = [IO.Path]::GetFileNameWithoutExtension($item)
		$out = Join-Path $work $name
		dotnet publish (Join-Path $root $item) -c ReleaseLocal -f net10.0 -r $rid --self-contained -o $out -tl:off -v quiet
		if ($LASTEXITCODE -ne 0) { throw "The publish of $item failed." }
		$probes = Join-Path $root (Split-Path $item) 'aot-probes.txt'
		if (Test-Path -LiteralPath $probes) {
			foreach ($probe in @(Get-Content $probes | Where-Object { $_.Trim() -and -not $_.StartsWith('#') })) {
				dotnet publish (Join-Path $root $probe.Trim()) -c ReleaseLocal -f net10.0 -r $rid -o (Join-Path $out 'probe-aot') -tl:off -v quiet
				if ($LASTEXITCODE -ne 0) { throw "The publish of $probe failed." }
			}
		}
		icacls $work /setowner '*S-1-5-32-544' /T /Q | Out-Null
		if ($LASTEXITCODE -ne 0) { throw 'The owner of the published files could not be set.' }

		$tests = Get-ChildItem $out -Filter '*.Tests.exe' | Select-Object -First 1
		if (-not $tests) { throw "No test program was published for $item." }

		$log = Join-Path $work "$name.log"
		$marker = "$log.exit"
		$arguments = @('--filter-trait', 'Category=WindowsSystem', '--fail-skips', 'on', '--minimum-expected-tests', '1', '--output', 'Detailed')
		if ($Filter) { $arguments += @('--filter-class', $Filter) }
		$quoted = ($arguments | ForEach-Object { "'$($_.Replace("'", "''"))'" }) -join ' '
		$wrapper = Join-Path $work "$name.ps1"
		# The task does not have the environment of this shell. Tests that make local accounts run only where this says so.
		Set-Content -Path $wrapper -Value @(
			"`$env:GOLDBULL_SSH_DISPOSABLE_MACHINE = '$(if ($disposable) { '1' } else { '0' })'"
			"& '$($tests.FullName)' $quoted *> '$log'"
			"Set-Content -Path '$marker' -Value `$LASTEXITCODE"
		)

		$task = "goldbull-ssh-$name"
		$action = New-ScheduledTaskAction -Execute (Join-Path $PSHOME 'pwsh.exe') -Argument "-NoProfile -NonInteractive -File `"$wrapper`""
		$principal = New-ScheduledTaskPrincipal -UserId 'SYSTEM' -LogonType ServiceAccount -RunLevel Highest
		$settings = New-ScheduledTaskSettingsSet -ExecutionTimeLimit (New-TimeSpan -Minutes $Minutes)
		Register-ScheduledTask -TaskName $task -Action $action -Principal $principal -Settings $settings -Force | Out-Null

		try {
			Start-ScheduledTask -TaskName $task
			$deadline = (Get-Date).AddMinutes($Minutes + 1)

			# 267009 means running, 267011 means not yet run.
			do {
				Start-Sleep -Seconds 2
				$result = (Get-ScheduledTaskInfo -TaskName $task).LastTaskResult
				$state = (Get-ScheduledTask -TaskName $task).State
				$finished = (Test-Path $marker) -or ($state -eq 'Ready' -and $result -notin 267009, 267011)
			} until ($finished -or (Get-Date) -gt $deadline)

			Start-Sleep -Seconds 2
		}
		finally {
			Stop-ScheduledTask -TaskName $task -ErrorAction SilentlyContinue
			Unregister-ScheduledTask -TaskName $task -Confirm:$false
		}

		Write-Host "::group::$item"
		if (Test-Path $log) { Get-Content $log } else { Write-Host 'No log was written.' }
		Write-Host '::endgroup::'

		$code = if (Test-Path $marker) { (Get-Content $marker -Raw).Trim() } else { 'no exit code' }
		if ($code -ne '0') { $failed += "$item ($code)" }
	}
}
finally {
	Remove-Item -LiteralPath $WorkFolder -Recurse -Force -ErrorAction SilentlyContinue

	if ($disposable) {
		Restore-Machine $lockout
	}
}

if ($failed.Count -gt 0) {
	Write-Host "Failed as SYSTEM: $($failed -join ', ')"
	exit 1
}

exit 0
