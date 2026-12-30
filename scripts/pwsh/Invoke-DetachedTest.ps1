# ----------------------------------------------------------------------------------
# Copyright (c) 2026 Sailesh Bellamkonda.
# Licensed under the MIT License. See LICENSE file in the project root for full license information.
# ----------------------------------------------------------------------------------

<#
.SYNOPSIS
	Runs a built test assembly on a Windows runner in a process of its own, with a deadline.

.DESCRIPTION
	A program that the tests leave behind, such as the wsl.exe that keeps the Docker of a distribution running, can
	inherit the output of a test step and hold the step open until the job is cancelled, which keeps no log. Here the
	tests run in a process that inherits nothing of the step and write into a file, which this script prints while they
	run, with the free memory and disk of the runner every minute and their lowest values at the end. At the deadline it
	lists the processes of the run and the commands the library had not finished, stops the tests and fails. The deadline
	is the time limit of the tests: a --timeout of the tests below it would end them without the list. A runner whose VM
	stops responding runs neither this nor any step limit; only the job limit ends such a job.

.PARAMETER Assembly
	The test assembly. It runs in its own folder.

.PARAMETER Arguments
	The options of the test runner.

.PARAMETER Name
	Names the files of the run.

.PARAMETER DeadlineMinutes
	When the tests are stopped.

.PARAMETER End
	The time at which the tests end at the latest.

.PARAMETER CheckCleanup
	Fails when the watchdog left something of a test run on the Docker in the distributions of the library.

.PARAMETER Prune
	'wslc' removes every container and image of wslc after the tests, 'wsl' every one of the Docker in the distributions
	of the library. Only for a runner that is thrown away.
#>
[CmdletBinding()]
param(
	[Parameter(Mandatory)][string]$Assembly,
	[string[]]$Arguments = @(),
	[Parameter(Mandatory)][string]$Name,
	[int]$DeadlineMinutes = 20,
	[DateTime]$End = [DateTime]::MaxValue,
	[switch]$CheckCleanup,
	[ValidateSet('', 'wslc', 'wsl')][string]$Prune = ''
)

$run = Join-Path $env:RUNNER_TEMP "$Name.cmd"
$options = @($Arguments | ForEach-Object { if ($_ -match '\s') { "`"$_`"" } else { $_ } }) -join ' '
Set-Content -Path $run -Value @(
	'@echo off'
	'chcp 65001 > nul'
	"dotnet `"$Assembly`" $options > `"%RUNNER_TEMP%\$Name.log`" 2>&1"
	"> `"%RUNNER_TEMP%\$Name.exit`" echo %ERRORLEVEL%"
)

function Show-NewLines {
	$lines = @(Get-Content -Path $log -ErrorAction SilentlyContinue)
	$lines | Select-Object -Skip $script:shown | Write-Host
	$script:shown = [Math]::Max($script:shown, $lines.Count)
}

# The containers take memory from the VM of wslc or of a distribution, and that VM from the runner.
function Measure-Machine {
	$memory = (Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory / 1MB
	$disk = [IO.DriveInfo]::new($env:SystemDrive).AvailableFreeSpace / 1GB
	$script:lowestMemory = [Math]::Min($script:lowestMemory, $memory)
	$script:lowestDisk = [Math]::Min($script:lowestDisk, $disk)
	if ([DateTime]::UtcNow -ge $script:nextReport) {
		Write-Host ('Free on the runner: {0:N1} GB of memory, {1:N1} GB on {2}' -f $memory, $disk, $env:SystemDrive)
		$script:nextReport = [DateTime]::UtcNow.AddMinutes(1)
	}
}

# What carries a session id and not the id of zeros, which marks what was made without cleanup.
function Find-SessionResources([string]$distribution) {
	$docker = @('--distribution', $distribution, '--user', 'root', '--exec', '/usr/bin/docker')
	$label = 'label=gb.berth.cleanup-session'
	foreach ($list in @(@('ps', '--all', '--no-trunc'), @('network', 'ls'), @('volume', 'ls'), @('image', 'ls'))) {
		$all = @(wsl @docker @list --quiet --filter $label)
		if ($LASTEXITCODE -ne 0) { "$($list[0]):not-listed"; continue }
		$kept = @(wsl @docker @list --quiet --filter "$label=00000000-0000-0000-0000-000000000000")
		$all | Where-Object { $_ -and $_ -notin $kept } | ForEach-Object { "$($list[0]):$_" }
	}
}

$failed = $false
$log = Join-Path $env:RUNNER_TEMP "$Name.log"
$exit = Join-Path $env:RUNNER_TEMP "$Name.exit"
# The Berth tests write the commands of the library here, each with the test or fixture that ran it.
$env:GB_BERTH_TEST_CLI_TRACE = Join-Path $env:RUNNER_TEMP "$Name.trace"
# The tests of the network and of the choice of runtime write what they saw here.
$env:GB_BERTH_HOST_REPORT = Join-Path $env:RUNNER_TEMP "$Name-host-report.txt"
$env:GB_BERTH_NETWORK_REPORT = Join-Path $env:RUNNER_TEMP "$Name-network-report.txt"

Write-Host "== $Name"
$script:shown = 0
$script:lowestMemory = [double]::MaxValue
$script:lowestDisk = [double]::MaxValue
$script:nextReport = [DateTime]::UtcNow
Measure-Machine
# Without -NoNewWindow and without redirection, Start-Process passes no handle of this step on.
$tests = Start-Process -FilePath cmd.exe -ArgumentList '/c', "`"$run`"" -WorkingDirectory (Split-Path -Parent $Assembly) -WindowStyle Hidden -PassThru
$deadline = [DateTime]::UtcNow.AddMinutes($DeadlineMinutes)
if ($deadline -gt $End) { $deadline = $End }
while (-not $tests.HasExited -and [DateTime]::UtcNow -lt $deadline) {
	Start-Sleep -Seconds 10
	Show-NewLines
	Measure-Machine
}

if (-not $tests.HasExited) {
	Write-Host "::error::The tests of $Name did not end in time and were stopped."
	Get-CimInstance Win32_Process -Filter "Name='dotnet.exe' OR Name LIKE 'GoldBull.Berth%' OR Name='wsl.exe' OR Name='wslc.exe' OR Name='docker.exe' OR Name='powershell.exe'" |
		ForEach-Object { "$($_.ProcessId) parent=$($_.ParentProcessId) started=$($_.CreationDate.ToString('HH:mm:ss')) $($_.CommandLine)" }
	$trace = @(Get-Content -Path $env:GB_BERTH_TEST_CLI_TRACE -ErrorAction SilentlyContinue)
	$completed = @{}
	foreach ($line in $trace) {
		$part = $line -split ' '
		if ($part[2] -eq 'Completed') { $completed[$part[1]] = $true }
	}
	'Commands of the library that had not ended; with an Exited line the program ended and its output did not:'
	$trace | Where-Object { -not $completed[($_ -split ' ')[1]] }
	'The last commands of the library:'
	$trace | Select-Object -Last 30
	taskkill /T /F /PID $tests.Id
	Show-NewLines
	$failed = $true
}
else {
	Show-NewLines
	if (-not (Test-Path $exit)) {
		Write-Host "::error::The tests of $Name ended without an exit code."
		$failed = $true
	}
	elseif ([int](Get-Content -Path $exit -TotalCount 1) -ne 0) {
		$failed = $true
	}
}

Write-Host ('Lowest free on the runner during {0}: {1:N1} GB of memory, {2:N1} GB on {3}' -f $Name, $script:lowestMemory, $script:lowestDisk, $env:SystemDrive)

if ($CheckCleanup) {
	$distributions = @(wsl --list --quiet | Where-Object { $_ -like 'berth-*' })
	if (-not $distributions) { Write-Host "::warning::$Name left no distribution to check." }
	foreach ($distribution in $distributions) {
		# The watchdog starts its work when the test process has ended.
		foreach ($attempt in 1..18) {
			$left = @(Find-SessionResources $distribution)
			if (-not $left) { break }
			Start-Sleep -Seconds 5
		}
		if ($left) {
			Write-Host "::error::The watchdog of $Name left in ${distribution}: $($left -join ' ')"
			$failed = $true
		}
		else {
			Write-Host "Nothing of a test run is left in $distribution."
		}
	}
}

if ($Prune -eq 'wslc') {
	foreach ($id in @(wslc list --all --quiet --no-trunc)) { wslc rm --force --volumes $id }
	foreach ($id in @(wslc image ls --quiet --no-trunc | Sort-Object -Unique)) { wslc image rm --force $id }
}
elseif ($Prune -eq 'wsl') {
	foreach ($distribution in (wsl --list --quiet | Where-Object { $_ -like 'berth-*' })) {
		wsl --distribution $distribution --user root --exec /bin/sh -c 'd=/usr/bin/docker; $d ps --all --quiet | xargs -r $d rm --force --volumes; $d system prune --all --force --volumes'
	}
}

exit ([int]$failed)
