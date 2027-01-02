# ----------------------------------------------------------------------------------
# Copyright (c) 2026 Sailesh Bellamkonda.
# Licensed under the MIT License. See LICENSE file in the project root for full license information.
# ----------------------------------------------------------------------------------

<#
.SYNOPSIS
	Runs the unit tests, the integration tests or both, with the filters of the CI workflow.

.DESCRIPTION
	Builds dotnet-projects.linux.slnf once, then runs `dotnet test --project <project> --no-build` for each test project of the tier and ends with a short summary.
	The test projects are the entries of the solution filter below test/ whose file name ends in .Tests.csproj. Run it from any folder.

	Unit (default): every test project except the nine container projects and the four browser projects, with the Docker and
	ContainerLab tests filtered out. It needs no container engine.

	Integration: the projects that have Docker-backed tests (those tests only) and the nine container projects (whole), always without the ContainerLab labs.
	It needs a container engine: when `docker info` does not answer, the script stops with exit code 2 before it builds anything.

	All: Unit, then Integration, over one build.

	Not run: the browser projects (Chrome, they run dotnet themselves), the ContainerLab labs and the Gated tier (see the note at the end of the run).

	Exit code: 0 all runs passed (a run that found no tests does not count as a failure), 1 the build or a run failed, 2 the environment is missing something.

.PARAMETER Tier
	Unit (default), Integration or All.

.PARAMETER Configuration
	Debug (default), ReleaseLocal or Release. Debug and ReleaseLocal resolve NuGet packages from the global packages folder instead of copying them.

.EXAMPLE
	./scripts/pwsh/Invoke-Tests.ps1
	The unit tests, in Debug.

.EXAMPLE
	./scripts/pwsh/Invoke-Tests.ps1 -Tier Integration
	The integration tests, in Debug (needs a container engine).

.EXAMPLE
	./scripts/pwsh/Invoke-Tests.ps1 -Tier All -Configuration Release
	Unit, then integration, in Release.
#>

[CmdletBinding(SupportsShouldProcess)]
param(
	[ValidateSet('Unit', 'Integration', 'All')]
	[string]$Tier = 'Unit',

	[ValidateSet('Debug', 'Release', 'ReleaseLocal')]
	[string]$Configuration = 'Debug'
);

Set-StrictMode -Version Latest;
$ErrorActionPreference = 'Stop';

# ValidateSet ignores case and keeps what was typed, but the output folders (bin/Debug) do not.
$Configuration = @('Debug', 'Release', 'ReleaseLocal') -eq $Configuration | Select-Object -First 1;

# The container projects: projects with container-backed tests that Unit leaves out as a whole and Integration runs whole, their other tests included.
$containerBound = @(
	'NetTiller.Integration.Workflow.Tests', 'Workflow.Store.PostgreSQL.Tests', 'Workflow.Store.Http.Tests', 'Workflow.Api.Tests',
	'OpsRotaPlus.PostgreSQL.Tests', 'Agent.General.Tests', 'Agent.Test.Tests', 'Agent.DTFx.Test.Tests',
	'Berth.Tests'
);

# Projects that drive a browser (Chrome) and run dotnet themselves: in neither tier.
$browser = @('Apps.Workflow.Server.Selenium.Tests', 'Apps.Workflow.Wasm.Selenium.Tests', 'Ui.CustomHost.Selenium.Tests', 'Ui.DashboardHost.Selenium.Tests', 'Ui.ShellApp.Selenium.Tests');

# The trait filters of the CI steps: repeated --filter-trait options are alternatives, each --filter-not-trait excludes.
$unitFilter = '--filter-not-trait', 'Category=Docker', '--filter-not-trait', 'Category=ContainerLab';
$dockerFilter = '--filter-trait', 'Category=Docker', '--filter-not-trait', 'Category=ContainerLab';
$wholeFilter = '--filter-not-trait', 'Category=ContainerLab';

$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path;
$dryRun = -not $PSCmdlet.ShouldProcess("$Tier tests in $Configuration", 'Build and run');

function Stop-Run([string]$Message) {
	Write-Host "Error: $Message" -ForegroundColor Red;
	exit 2;
}

# `docker info` answers only when a container engine runs.
function Test-DockerEngine {
	if (-not (Get-Command docker -CommandType Application -ErrorAction SilentlyContinue)) {
		return $false;
	}

	& docker info *> $null;
	return $LASTEXITCODE -eq 0;
}

# Whether any source file of the project carries the Docker trait.
function Test-DockerTests([string]$Path) {
	$files = Get-ChildItem -LiteralPath (Join-Path $root (Split-Path $Path)) -Filter '*.cs' -Recurse -File | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' };
	return $null -ne ($files | Select-String -Pattern 'Trait\(\s*"Category"\s*,\s*"Docker"\s*\)' | Select-Object -First 1);
}

function New-Step([string]$StepTier, $Project, [string[]]$Filter) {
	return [pscustomobject]@{ Tier = $StepTier; Name = $Project.Name; Argument = @('test', '--project', $Project.Path, '-c', $Configuration, '--no-build') + $Filter };
}

# The test projects: the entries of the Linux solution filter below test/ whose file name ends in .Tests.csproj.
$entries = (Get-Content -LiteralPath (Join-Path $root 'dotnet-projects.linux.slnf') -Raw | ConvertFrom-Json).solution.projects;
$projects = @($entries | ForEach-Object { $_.Replace('\', '/') } | Where-Object { $_.StartsWith('test/') -and $_.EndsWith('.Tests.csproj') } |
	ForEach-Object { [pscustomobject]@{ Name = [IO.Path]::GetFileNameWithoutExtension($_); Path = $_ } });

foreach ($name in $containerBound + $browser) {
	if ($name -notin $projects.Name) {
		Write-Warning "'$name' is named in this script but is no test project of dotnet-projects.linux.slnf: update the lists at the top.";
	}
}

$steps = [System.Collections.Generic.List[object]]::new();
$steps.Add([pscustomobject]@{ Tier = 'Build'; Name = 'dotnet-projects.linux.slnf'; Argument = @('build', 'dotnet-projects.linux.slnf', '-c', $Configuration) });
$testable = @($projects | Where-Object { $_.Name -notin $browser });
if ($Tier -ne 'Integration') {
	foreach ($project in $testable | Where-Object { $_.Name -notin $containerBound }) {
		$steps.Add((New-Step 'Unit' $project $unitFilter));
	}
}

if ($Tier -ne 'Unit') {
	foreach ($project in $testable) {
		if ($project.Name -in $containerBound) {
			$steps.Add((New-Step 'Integration' $project $wholeFilter));
		}
		elseif (Test-DockerTests $project.Path) {
			$steps.Add((New-Step 'Integration' $project $dockerFilter));
		}
	}
}

if (-not $dryRun) {
	if (-not (Get-Command dotnet -CommandType Application -ErrorAction SilentlyContinue)) {
		Stop-Run 'dotnet was not found on PATH (the SDK of global.json is needed).';
	}

	if ($Tier -ne 'Unit' -and -not (Test-DockerEngine)) {
		Stop-Run "The integration tests need a container engine and 'docker info' did not answer. Start Docker (Rancher Desktop, Docker Desktop, ...) or run -Tier Unit.";
	}
}

$wsl = $env:WSL_DISTRO_NAME -or ((Test-Path /proc/version) -and (Get-Content /proc/version -TotalCount 1) -match 'microsoft');
if ($Tier -ne 'Unit' -and $wsl -and -not $env:TESTCONTAINERS_HOST_OVERRIDE) {
	Write-Warning "WSL without TESTCONTAINERS_HOST_OVERRIDE: the Testcontainers-backed tests may fail with a ResourceReaperException. Set TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1 first (docs/dev/development-process.md, 'Testcontainers and Docker'); this script never sets it.";
}

$results = [System.Collections.Generic.List[object]]::new();
Push-Location -LiteralPath $root;
try {
	foreach ($step in $steps) {
		Write-Host ('dotnet ' + ($step.Argument -join ' ')) -ForegroundColor Cyan;
		if ($dryRun) {
			continue;
		}

		$argument = $step.Argument;
		& dotnet @argument;
		$results.Add([pscustomobject]@{ Tier = $step.Tier; Project = $step.Name; Exit = $LASTEXITCODE });
		Write-Host '';
		if ($step.Tier -eq 'Build' -and $LASTEXITCODE -ne 0) {
			Write-Host 'The build failed, so no test ran.' -ForegroundColor Red;
			break;
		}
	}
}
finally {
	Pop-Location;
}

$code = 0;
if (-not $dryRun) {
	Write-Host '';
	$results | Format-Table -AutoSize Tier, Project, @{ Name = 'Result'; Expression = { switch ($_.Exit) { 0 { 'Passed' } 8 { 'No tests' } default { "Failed (exit $_)" } } } } | Out-Host;
	$failed = @($results | Where-Object { $_.Exit -notin 0, 8 });
	$passed = @($results | Where-Object { $_.Exit -eq 0 -and $_.Tier -ne 'Build' });
	if ($failed.Count -gt 0) {
		Write-Host "FAILED: $($failed.Count) of $($results.Count) step(s) failed." -ForegroundColor Red;
		$code = 1;
	}
	elseif ($passed.Count -eq 0) {
		Write-Host 'FAILED: no test ran.' -ForegroundColor Red;
		$code = 1;
	}
	else {
		Write-Host "PASSED: $($passed.Count) run(s) passed." -ForegroundColor Green;
	}
}

Write-Host '';
Write-Host 'Not run by this script:' -ForegroundColor Yellow;
if ($Tier -eq 'Unit') {
	Write-Host "  - Integration: the Docker-backed tests and the $($containerBound.Count) container projects (-Tier Integration).";
}

Write-Host "  - Browser projects (they need Chrome and run dotnet themselves): $($browser -join ', ').";
Write-Host '  - ContainerLab labs and the Gated tier (vendor images): dotnet test --project <test project> --filter-trait Category=ContainerLab [--filter-not-trait Lab=Gated]';
Write-Host "    (docs/dev/development-process.md, 'Docker-backed test tiers').";
Write-Host '  - Outside dotnet-projects.linux.slnf: Sap.NCo, the SAP tests, WinNative.Tests and the native-AOT smoke hosts.';
exit $code;
