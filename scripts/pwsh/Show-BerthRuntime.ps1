# ----------------------------------------------------------------------------------
# Copyright (c) 2026 Sailesh Bellamkonda.
# Licensed under the MIT License. See LICENSE file in the project root for full license information.
# ----------------------------------------------------------------------------------

<#
.SYNOPSIS
	Shows what the Berth tests of a CI job saw and what they left on the engines. It only shows, so it never fails.

.PARAMETER Require
	The requirements of the test group, as given to Initialize-BerthRuntime.ps1; they name the engines to show.

.EXAMPLE
	./scripts/pwsh/Show-BerthRuntime.ps1 -Require 'wsl'
#>
[CmdletBinding()]
param(
	[Parameter(Mandatory)]
	[string]$Require
)

$ErrorActionPreference = 'Continue'
$env:WSL_UTF8 = '1'
$needs = @($Require -split ' ' | Where-Object { $_ })

foreach ($report in Get-ChildItem -Path $env:RUNNER_TEMP -Filter '*-report.txt' -ErrorAction SilentlyContinue) {
	"== $($report.Name)"
	Get-Content -LiteralPath $report.FullName
}

if ($needs -contains 'nerdctl') {
	$hung = Join-Path $env:RUNNER_TEMP 'hung-processes.txt'
	if (Test-Path -LiteralPath $hung) { Get-Content -LiteralPath $hung } else { 'The tests ended before the watcher looked.' }
	sudo nerdctl ps --all --no-trunc
	sudo nerdctl network ls
	sudo journalctl --no-pager --lines 50 --unit containerd --unit buildkit
}

if ($needs -contains 'windows-engine') {
	Get-Service -Name docker -ErrorAction SilentlyContinue | Format-List Name, Status, StartType
	docker ps --all --no-trunc
	docker network ls
	foreach ($id in (docker ps --all --quiet)) { "== windows logs $id"; docker logs --tail 50 $id }
}

if ($needs -contains 'firewall-log') {
	Get-NetFirewallProfile | Format-Table Name, Enabled, DefaultInboundAction
	Get-NetFirewallRule -Name 'GoldBull.Berth-NAT-*' -ErrorAction SilentlyContinue | ForEach-Object {
		$_ | Format-List Name, Enabled, Direction, Action, Profile
		$_ | Get-NetFirewallAddressFilter | Format-List LocalAddress, RemoteAddress
		$_ | Get-NetFirewallPortFilter | Format-List Protocol, LocalPort
	}
	'Blocked connections to the ports of the relays:'
	$blocked = Join-Path $env:SystemRoot 'System32\LogFiles\Firewall\pfirewall.log'
	if (Test-Path $blocked) { Select-String -Path $blocked -Pattern ' DROP TCP \S+ \S+ \d+ 428\d\d ' | Select-Object -Last 20 | ForEach-Object Line }
	Get-NetAdapter | Format-Table Name, Status
	Get-NetIPAddress -AddressFamily IPv4 | Format-Table InterfaceAlias, IPAddress, PrefixLength
}

if ($needs -contains 'wslc') {
	wslc list --all
	wslc network ls
	foreach ($id in (wslc list --all --quiet)) { "== wslc logs $id"; wslc logs $id }
}

if ($needs -contains 'wsl') {
	wsl --list --verbose
	foreach ($name in (wsl --list --quiet | Where-Object { $_ -like 'berth-*' })) {
		"Networking of WSL: $(wsl --distribution $name --user root --exec wslinfo --networking-mode)"
		wsl --distribution $name --user root --exec /usr/bin/docker ps --all
		wsl --distribution $name --user root --exec /usr/bin/docker network ls
		foreach ($id in (wsl --distribution $name --user root --exec /usr/bin/docker ps --all --quiet)) {
			"== wsl logs $id"
			wsl --distribution $name --user root --exec /usr/bin/docker logs --tail 50 $id
		}
		wsl --distribution $name --user root --exec /usr/bin/tail -n 100 /var/log/dockerd.log
		# What one call through wsl.exe costs; each docker command of the runtime is at least one.
		foreach ($program in @(@('/bin/true'), @('/usr/bin/docker', 'version'))) {
			$times = 1..5 | ForEach-Object { (Measure-Command { wsl --distribution $name --user root --exec @program | Out-Null }).TotalMilliseconds }
			"$($program -join ' '): $(($times | ForEach-Object { [int]$_ }) -join ', ') ms"
		}
	}
}

exit 0
