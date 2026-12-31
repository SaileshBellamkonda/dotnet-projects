# ----------------------------------------------------------------------------------
# Copyright (c) 2026 Sailesh Bellamkonda.
# Licensed under the MIT License. See LICENSE file in the project root for full license information.
# ----------------------------------------------------------------------------------

<#
.SYNOPSIS
	Prepares a CI runner for the Berth tests on a runtime other than the Docker of Ubuntu.

.DESCRIPTION
	Fails when something that the test group requires is missing, so that its tests cannot all skip. Also writes the
	properties file of Berth: a wait that never succeeds has to fail its test while the job still runs, and the default
	is one hour. A properties file rather than a variable: a configuration test removes the GB_BERTH_ variables of the
	test process, and another expects the timeout variable to be unset.

.PARAMETER Require
	What the group needs, separated by spaces: nerdctl (installed here), wslc, wsl (the library makes its distribution on
	first use), wsl-mirrored (before the first use of WSL), windows-engine (the Docker service of the runner), windows-containers, firewall-log.

.EXAMPLE
	./scripts/pwsh/Initialize-BerthRuntime.ps1 -Require 'wslc wsl'
#>
[CmdletBinding()]
param(
	[Parameter(Mandatory)]
	[string]$Require
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$env:WSL_UTF8 = '1'

# nerdctl drives the containerd that the runner's Docker installs, with the programs of the nerdctl-full bundle. The
# bundle is pinned and checked by its SHA-256; nerdctl is Apache-2.0, and nothing of the bundle is redistributed.
$nerdctlVersion = '2.4.5'
$nerdctlSha256 = 'b1469806059d46646877fe02981a943d41a35c99cf87d1fc18966ac893bcf9b1'

function Install-Nerdctl {
	$archive = Join-Path $env:RUNNER_TEMP 'nerdctl-full.tar.gz'
	Invoke-WebRequest -MaximumRetryCount 3 -RetryIntervalSec 5 -OutFile $archive `
		-Uri "https://github.com/containerd/nerdctl/releases/download/v$nerdctlVersion/nerdctl-full-$nerdctlVersion-linux-amd64.tar.gz"
	if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $nerdctlSha256) { throw 'The nerdctl bundle does not have the pinned SHA-256.' }
	sudo tar -C /usr/local -xzf $archive
	# The containerd of the runner keeps running; the builds need the BuildKit of the bundle beside it.
	sudo systemctl daemon-reload
	sudo systemctl start buildkit
	timeout 30 bash -c 'until sudo buildctl debug workers; do sleep 1; done'
	sudo nerdctl version
	sudo nerdctl run --rm alpine:3.20.0 echo ready
	# Keeps the processes of a test run that hangs, for Show-BerthRuntime.ps1.
	bash -c 'nohup bash -c ''sleep 720; ps -eo pid,ppid,lstart,args | grep -E "nerdctl|buildctl|Berth.Tests" > "$RUNNER_TEMP/hung-processes.txt"'' > /dev/null 2>&1 &'
}

# A pull of wslc can hang without ending, so each attempt has a deadline; two more follow the first.
function Get-WslcImage([string]$Image) {
	$attempts = 3
	for ($attempt = 1; $attempt -le $attempts; $attempt++) {
		Write-Host "wslc pull $Image (attempt $attempt of $attempts)"
		$pull = Start-Process -FilePath wslc -ArgumentList 'pull', $Image -NoNewWindow -PassThru
		# Without the handle, ExitCode of a process that has ended is empty.
		$null = $pull.Handle
		if ($pull.WaitForExit([TimeSpan]::FromMinutes(2))) {
			if ($pull.ExitCode -eq 0) { return }
			Write-Host "The pull ended with exit code $($pull.ExitCode)."
		}
		else {
			$pull.Kill($true)
			Write-Host 'The pull did not end within 2 minutes.'
		}
		if ($attempt -lt $attempts) { Start-Sleep -Seconds (15 * $attempt) }
	}
	throw "wslc could not pull $Image in $attempts attempts."
}

# The service of the runner's engine is at times not running yet when a job starts.
function Start-WindowsEngine {
	$service = Get-Service -Name docker
	"The Docker service is $($service.Status)."
	if ($service.Status -eq 'Stopped') { Start-Service -InputObject $service }
	$service.WaitForStatus('Running', [TimeSpan]::FromMinutes(2))
	# The engine answers a little after its service runs.
	$PSNativeCommandUseErrorActionPreference = $false
	$deadline = [DateTime]::UtcNow.AddMinutes(2)
	do {
		docker version *> $null
		if ($LASTEXITCODE -eq 0) { break }
		Start-Sleep -Seconds 5
	} while ([DateTime]::UtcNow -lt $deadline)
	$PSNativeCommandUseErrorActionPreference = $true
	docker version
}

foreach ($need in ($Require -split ' ' | Where-Object { $_ })) {
	switch ($need) {
		'nerdctl' { Install-Nerdctl }
		'wslc' {
			wslc version
			# Also shows the processors and the memory that the VM of wslc has.
			Get-WslcImage 'alpine:3.20.0'
			wslc run --rm alpine:3.20.0 sh -c 'nproc; head -n 1 /proc/meminfo'
		}
		'wsl' { wsl --version }
		'wsl-mirrored' {
			# With the default network of a hosted runner, several transfers at once over a published port stall.
			Set-Content -LiteralPath (Join-Path $env:USERPROFILE '.wslconfig') -Value '[wsl2]', 'networkingMode=mirrored'
			wsl --shutdown
		}
		'windows-engine' { Start-WindowsEngine }
		'windows-containers' {
			docker images
			$system = docker version --format '{{.Server.Os}}'
			if ($system -ne 'windows') { throw "The engine of the runner serves '$system' containers." }
		}
		# So that a connection that the firewall drops shows in the diagnostics.
		'firewall-log' { Set-NetFirewallProfile -All -LogBlocked True -LogMaxSizeKilobytes 32767 }
		default { throw "Unknown requirement '$need'." }
	}
}

Set-Content -Path (Join-Path $HOME '.gb-berth.properties') -Value 'wait.strategy.timeout=00:05:00'
