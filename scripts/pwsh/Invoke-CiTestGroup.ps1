<#
.SYNOPSIS
	Runs the tests of one group of .github/ci/test-groups.json from the build output.

.DESCRIPTION
	Each run of the group is one of:

		a test project  restored, then its test assembly is run with 'dotnet <assembly>' and the Microsoft.Testing.Platform
				options, with a TRX report under artifacts/test-results. No build happens, and the assembly may
				have been built on another operating system: 'dotnet test --no-build' would expect the apphost of
				the machine that runs it.
		a program       ('assembly' and 'arguments') another assembly of the build output of a project, run the same way.
		a script        a script of the repository, with its 'arguments', that checks or tests by itself.

	On Windows every test run excludes the categories Docker and ContainerLab, because a hosted Windows runner cannot run
	Linux containers, and ends after ten minutes. A run that fails does not stop the later ones; the script exits 1 at the
	end when any failed. A test run in which no test is left to run fails.

.PARAMETER Group
	The id of the group.

.PARAMETER ConfigPath
	The CI config.

.PARAMETER Configuration
	The configuration of the build output.

.PARAMETER Runtime
	The Berth runtime of the run, for a group with 'runtimes'.

.EXAMPLE
	./scripts/pwsh/Invoke-CiTestGroup.ps1 -Group logmgmt
#>
[CmdletBinding()]
param(
	[Parameter(Mandatory)]
	[string]$Group,

	[string]$ConfigPath = (Join-Path $PSScriptRoot '../../.github/ci/test-groups.json'),

	[string]$Configuration = 'Release',

	[string]$Runtime = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$config = Get-Content -LiteralPath $ConfigPath -Raw | ConvertFrom-Json -AsHashtable
$os = if ($IsWindows) { 'windows' } else { 'linux' }

$selected = @($config.groups | Where-Object { $_.id -eq $Group })
if ($selected.Count -ne 1) {
	throw "The CI config has $($selected.Count) groups with the id '$Group'."
}

# The paths of the main assemblies of a project, one per target framework, as MSBuild computes them on this machine.
function Get-TargetPaths([string]$Project) {
	# The restore fills the package cache, which the static web assets of the hosts point into; it builds nothing.
	dotnet restore $Project -p:ContinuousIntegrationBuild=true | Out-Host
	if ($LASTEXITCODE -ne 0) { throw "The restore of $Project failed." }
	$properties = @("-p:Configuration=$Configuration", '-p:ContinuousIntegrationBuild=true')
	$declared = dotnet msbuild $Project -getProperty:TargetFramework -getProperty:TargetFrameworks @properties | ConvertFrom-Json
	if ($LASTEXITCODE -ne 0) { throw "MSBuild could not read the target frameworks of $Project." }
	$single = $declared.Properties.TargetFramework
	$frameworks = @(if ($single) { $single } else { $declared.Properties.TargetFrameworks -split ';' | Where-Object { $_ } })
	foreach ($framework in $frameworks) {
		$path = dotnet msbuild $Project -getProperty:TargetPath "-p:TargetFramework=$framework" @properties
		if ($LASTEXITCODE -ne 0 -or -not $path) { throw "MSBuild gave no TargetPath for $Project ($framework)." }
		"$path".Trim()
	}
}

# Runs one assembly of the build output and gives its exit code.
function Invoke-Assembly([string]$Assembly, [string[]]$Arguments, [string]$Folder) {
	Push-Location $Folder
	try {
		# nerdctl reaches the containerd of the host as root only. Wrapping nerdctl in sudo instead would leave commands that
		# the library cannot kill.
		if ($Runtime -eq 'nerdctl') {
			sudo --preserve-env env "PATH=$env:PATH" "HOME=$HOME" dotnet $Assembly @Arguments | Out-Host
		}
		else {
			dotnet $Assembly @Arguments | Out-Host
		}
		return $LASTEXITCODE
	}
	finally {
		Pop-Location
	}
}

# Runs one assembly of a Berth runtime group on Windows, in a process of its own with a deadline.
function Invoke-Detached([hashtable]$Run, [string]$Assembly, [string[]]$Arguments, [string]$Name) {
	$detached = @{
		Assembly        = $Assembly
		Arguments       = $Arguments
		Name            = $Name
		DeadlineMinutes = if ($Run['deadline']) { $Run.deadline } else { $settings.deadline }
		End             = $end
		CheckCleanup    = [bool]$settings['checkCleanup']
		Prune           = if ($settings['prune']) { $Runtime } else { '' }
	}
	& (Join-Path $PSScriptRoot 'Invoke-DetachedTest.ps1') @detached | Out-Host
	return $LASTEXITCODE
}

function Invoke-TestProject([hashtable]$Run) {
	$assemblies = @(Get-TargetPaths $Run.project)
	if ($assemblies.Count -eq 0) { throw "$($Run.project) has no target framework." }

	# A program of a project runs once and reads its arguments relative to the repository.
	if ($Run['assembly']) {
		return Invoke-Assembly (Join-Path (Split-Path -Parent $assemblies[0]) $Run.assembly) @($Run['arguments']) $root
	}

	$code = 0
	foreach ($assembly in $assemblies) {
		# The framework is the name of the output folder; it keeps the reports of several frameworks apart.
		$base = if ($Runtime) { "$($Run.name)-$Runtime" } else { $Run.name }
		$name = if ($assemblies.Count -eq 1) { $base } else { "$base-$(Split-Path -Leaf (Split-Path -Parent $assembly))" }
		$filters = @("$($Run['filter'])" -split '\s+' | Where-Object { $_ })
		if ($IsWindows) {
			$filters += @("$($Run['windowsFilter'])" -split '\s+' | Where-Object { $_ })
		}
		# A group of a Berth runtime selects its tests itself and has its own deadlines.
		if ($IsWindows -and -not $Runtime) {
			$filters += '--filter-not-trait', 'Category=Docker', '--filter-not-trait', 'Category=ContainerLab', '--timeout', '10m'
			if ($Run['windowsTimeout']) { $filters[-1] = $Run.windowsTimeout }
		}
		# Linux containers run there, but ContainerLab needs an engine that the Windows host reaches itself.
		if ($onWindowsRuntime) {
			$filters += '--filter-not-trait', 'Category=ContainerLab'
		}
		$arguments = $filters + @(
			'--report-xunit-trx', '--report-xunit-trx-filename', "$name.trx",
			'--results-directory', (Join-Path $root 'artifacts/test-results'))
		# Only the Linux runs feed the coverage gate.
		if ($Run['coverage'] -and -not $IsWindows) {
			$coverage = Join-Path $root "artifacts/coverage/$($Run.name)"
			New-Item -ItemType Directory -Force -Path $coverage | Out-Null
			$arguments += '--coverage', '--coverage-output-format', 'cobertura', '--coverage-output', (Join-Path $coverage "$name.cobertura.xml")
		}
		if ($Runtime -and $IsWindows) {
			$result = Invoke-Detached $Run $assembly $arguments $name
		}
		else {
			# A test runs in its output folder.
			$result = Invoke-Assembly $assembly $arguments (Split-Path -Parent $assembly)
		}
		if ($result -ne 0) { $code = $result }
	}
	return $code
}

$settings = @{}
$end = [DateTime]::MaxValue
if ($Runtime) {
	if (-not $selected[0]['runtimes'] -or -not $selected[0].runtimes.ContainsKey($Runtime)) { throw "The group '$Group' has no runtime '$Runtime'." }
	$settings = $selected[0].runtimes[$Runtime]
	$env:WSL_UTF8 = '1'
	# Without it the library chooses the runtime itself, which some groups test.
	if (-not $settings.ContainsKey('select') -or $settings.select) { $env:GB_BERTH_RUNTIME = $Runtime }
	if ($settings['total']) { $end = [DateTime]::UtcNow.AddMinutes($settings.total) }
}
# A group with 'windowsRuntime' runs its Docker tests on Windows too, on that Berth runtime. Its runs are detached, as
# those of the runtime groups: the wsl.exe that keeps Docker running would otherwise hold the step open.
$onWindowsRuntime = $IsWindows -and -not $Runtime -and [bool]$selected[0]['windowsRuntime']
if ($onWindowsRuntime) {
	$Runtime = $selected[0].windowsRuntime
	$settings = @{ deadline = 25 }
	$env:WSL_UTF8 = '1'
	$env:GB_BERTH_RUNTIME = $Runtime
}
$failed = [System.Collections.Generic.List[string]]::new()
Push-Location $root
try {
	foreach ($run in $selected[0].runs) {
		if ($run['os'] -and $run.os -notcontains $os) { continue }
		if ($run['afterSuccess'] -and $failed.Count -gt 0) {
			Write-Host "::warning::$($run.title) did not run, as a run before it failed."
			continue
		}
		if ([DateTime]::UtcNow -ge $end) {
			Write-Host "::error::$($run.title) did not run: the runs before it used all $($settings.total) minutes."
			$failed.Add($run.title)
			continue
		}

		Write-Host "::group::$($run.title)"
		$previous = @{}
		if ($run['env']) {
			foreach ($name in $run.env.Keys) {
				$previous[$name] = [Environment]::GetEnvironmentVariable($name)
				[Environment]::SetEnvironmentVariable($name, $run.env[$name])
			}
		}
		try {
			if ($run['script']) {
				$scriptArguments = @($run['arguments'])
				pwsh -NoProfile -File (Join-Path $root $run.script) @scriptArguments | Out-Host
				$code = $LASTEXITCODE
			}
			else {
				$code = Invoke-TestProject $run
			}
		}
		catch {
			Write-Host "$_"
			$code = 1
		}
		finally {
			foreach ($name in $previous.Keys) {
				[Environment]::SetEnvironmentVariable($name, $previous[$name])
			}
			Write-Host '::endgroup::'
		}

		# The images of one project would otherwise stay on the runner's disk for the rest of the group.
		if ($run['pruneImages']) {
			docker image prune --all --force | Out-Host
		}

		if ($code -ne 0) {
			$failed.Add($run.title)
			Write-Host "::error title=$($run.title)::failed with exit code $code"
		}
	}
}
finally {
	Pop-Location
}

if ($failed.Count -gt 0) {
	Write-Host "Failed: $($failed -join ', ')"
	exit 1
}
