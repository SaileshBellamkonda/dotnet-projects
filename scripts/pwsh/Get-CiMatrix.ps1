<#
.SYNOPSIS
	Turns .github/ci/test-groups.json into the matrices of the test jobs.

.DESCRIPTION
	Writes the job matrices, one test group per entry; a group of Berth runtimes has one entry per runtime:

		linux           every group that runs on Linux, from the Linux build output;
		windows         the groups that run on Windows from the Linux build output;
		windows-native  the groups that run on Windows from the Windows build output ('windowsBuild');
		linux-runtimes, windows-runtimes
				the groups that run Berth on another runtime ('runtimes').

	With GITHUB_OUTPUT set, each matrix is written as a step output of that name; otherwise it is printed.

.PARAMETER ConfigPath
	The CI config.

.EXAMPLE
	./scripts/pwsh/Get-CiMatrix.ps1
#>
[CmdletBinding()]
param(
	[string]$ConfigPath = (Join-Path $PSScriptRoot '../../.github/ci/test-groups.json')
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$config = Get-Content -LiteralPath $ConfigPath -Raw | ConvertFrom-Json -AsHashtable

function ConvertTo-Entry([hashtable]$Group, [string]$Os, [string]$Build, [string]$Runtime) {
	$settings = if ($Runtime) { $Group.runtimes[$Runtime] } else { @{} }
	$linux = $Os -eq 'linux'
	# The Berth runtime on which a Windows job of the group runs Linux containers.
	$windowsRuntime = if (-not $linux -and -not $Runtime) { "$($Group['windowsRuntime'])" } else { '' }
	# A Berth runtime has its own job timeout; a group without one has a timeout per operating system.
	$timeout = if ($Runtime) { $settings['timeout'] } elseif ($linux) { $Group['timeout'] } else { $Group['windowsJobTimeout'] }
	if (-not $timeout) { throw "The group '$($Group.id)' has no job timeout for $Os $Runtime." }
	return [ordered]@{
		id             = $Group.id
		name           = if ($Runtime) { "$($Group.id) ($Runtime)" } else { $Group.id }
		suffix         = if ($Runtime) { "-$Runtime" } else { '' }
		runtime        = $Runtime
		require        = if ($windowsRuntime) { (@($windowsRuntime) + @($Group['windowsRequire']) | Where-Object { $_ }) -join ' ' } else { @($settings['require']) -join ' ' }
		# The expected-skip list is kept per runtime.
		skips          = $Runtime
		archive        = "$($Group['archive'])"
		build          = $Build
		timeout        = $timeout
		# A hosted Windows runner cannot run Linux containers, so what the containers need stays on Linux.
		docker         = $linux -and [bool]$Group['docker']
		images         = if ($linux) { @($Group['images']) -join ' ' } else { '' }
		checkImages    = if ($linux) { @($Group['checkImages']) -join ' ' } else { '' }
		freeDisk       = [bool]$Group['freeDisk']
		ntcTemplates   = [bool]$Group['ntcTemplates']
		publishedHosts = [bool]$Group['publishedHosts']
		watchdogEngine = if ($settings['watchdogEngine']) { $settings.watchdogEngine } elseif ($linux -and $Group['watchdogCheck']) { 'docker' } else { '' }
	}
}

$plain = @($config.groups | Where-Object { -not $_['runtimes'] })
$runtimes = @($config.groups | Where-Object { $_['runtimes'] })
function ConvertTo-RuntimeEntries([string]$Os, [string]$Build) {
	foreach ($group in ($runtimes | Where-Object { $_.os -contains $Os })) {
		foreach ($runtime in ($group.runtimes.Keys | Sort-Object)) { ConvertTo-Entry $group $Os $Build $runtime }
	}
}

$matrices = [ordered]@{
	'linux'            = @($plain | Where-Object { $_.os -contains 'linux' } | ForEach-Object { ConvertTo-Entry $_ 'linux' 'linux' })
	'windows'          = @($plain | Where-Object { $_.os -contains 'windows' -and -not $_['windowsBuild'] } | ForEach-Object { ConvertTo-Entry $_ 'windows' 'linux' })
	'windows-native'   = @($plain | Where-Object { $_.os -contains 'windows' -and $_['windowsBuild'] } | ForEach-Object { ConvertTo-Entry $_ 'windows' 'windows' })
	'linux-runtimes'   = @(ConvertTo-RuntimeEntries 'linux' 'linux')
	'windows-runtimes' = @(ConvertTo-RuntimeEntries 'windows' 'windows')
}

foreach ($name in $matrices.Keys) {
	$json = [ordered]@{ include = $matrices[$name] } | ConvertTo-Json -Depth 4 -Compress
	if ($env:GITHUB_OUTPUT) {
		"$name=$json" | Out-File -LiteralPath $env:GITHUB_OUTPUT -Append -Encoding utf8
	}
	else {
		"$name=$json"
	}
}
