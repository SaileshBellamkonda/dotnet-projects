# ----------------------------------------------------------------------------------
# Copyright (c) 2026 Sailesh Bellamkonda.
# Licensed under the MIT License. See LICENSE file in the project root for full license information.
# ----------------------------------------------------------------------------------

<#
.SYNOPSIS
	Fails when a test run skipped a test that the expected-skip list does not name for the runtime of the run.

.DESCRIPTION
	A skipped test leaves a run green, so a test can stop running without anybody noticing. This check reads every *.trx report
	below -ResultsDirectory and looks up each skipped test (outcome NotExecuted) in the list: one line per test and runtime,
	written as 'test name | runtime | reason', where empty lines and lines that start with '#' are ignored. A listed test that ran
	is not an error, because whether a test is skipped depends on the host.

	The script needs PowerShell 7 only.

	EXIT CODE
	0 when every skipped test is listed; 2 for an unlisted skip; 3 for a list that cannot be read or has a malformed line;
	4 for no test result to check; 1 for any other failure.

.PARAMETER Runtime
	The runtime of the test run.

.PARAMETER ResultsDirectory
	The directory with the *.trx reports, searched recursively. Default: artifacts/test-results below the repository root.

.PARAMETER ListPath
	The expected-skip list. Default: test/berth/expected-skips.txt below the repository root.

.PARAMETER SelfTest
	Run the checks of the script itself against generated reports and lists and exit 0 when they all hold. No other parameter is used.

.EXAMPLE
	./scripts/pwsh/Test-ExpectedSkips.ps1 -Runtime docker

.EXAMPLE
	./scripts/pwsh/Test-ExpectedSkips.ps1 -SelfTest
#>
[CmdletBinding()]
param(
	[ValidateSet('docker', 'nerdctl', 'wslc', 'wsl', 'windows')]
	[string]$Runtime,

	[string]$ResultsDirectory,

	[string]$ListPath,

	[switch]$SelfTest
)

Set-StrictMode -Version Latest;
$ErrorActionPreference = 'Stop';

# Returns the names of the list that apply to the runtime.
function Read-ExpectedSkips {
	param([string]$Path, [string]$Runtime)

	$names = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::Ordinal);
	$number = 0;
	foreach ($line in [System.IO.File]::ReadAllLines($Path)) {
		$number++;
		if ([string]::IsNullOrWhiteSpace($line) -or $line.StartsWith('#')) {
			continue;
		}

		$fields = @($line.Split('|') | ForEach-Object { $_.Trim() });
		if ($fields.Count -ne 3 -or @($fields | Where-Object { $_ -eq '' }).Count -gt 0) {
			throw "Line $number of '$Path' is not 'test name | runtime | reason'.";
		}

		if ($fields[1] -ceq $Runtime) {
			[void]$names.Add($fields[0]);
		}
	}

	return , $names;
}

# Returns every test result of the reports with its name, whether it was skipped and the reason it gave.
function Read-TestResults {
	param([string]$Directory)

	$reports = @(Get-ChildItem -Path $Directory -Filter '*.trx' -File -Recurse -ErrorAction SilentlyContinue);
	foreach ($report in $reports) {
		$document = [System.Xml.XmlDocument]::new();
		$document.Load($report.FullName);
		foreach ($result in $document.SelectNodes('//*[local-name()="UnitTestResult"]')) {
			$output = $result.SelectSingleNode('*[local-name()="Output"]/*[local-name()="StdOut"]');
			[pscustomobject]@{
				Name    = $result.GetAttribute('testName');
				Skipped = $result.GetAttribute('outcome') -ceq 'NotExecuted';
				Reason  = if ($null -eq $output) { '' } else { $output.InnerText.Trim() };
			};
		}
	}
}

function New-ReportFixture {
	param([string]$Directory, [string[]]$Skipped)

	[void](New-Item -ItemType Directory -Path $Directory -Force);
	$results = @('<UnitTestResult testName="Suite.Ran" outcome="Passed" />');
	$results += @($Skipped | ForEach-Object { "<UnitTestResult testName=`"$_`" outcome=`"NotExecuted`"><Output><StdOut>Why.</StdOut></Output></UnitTestResult>" });
	$xml = "<TestRun xmlns=`"http://microsoft.com/schemas/VisualStudio/TeamTest/2010`"><Results>$($results -join '')</Results></TestRun>";
	Set-Content -Path (Join-Path $Directory 'fixture.trx') -Value $xml;
}

# Runs the script itself on fixtures, so that the exit codes a workflow sees are what is checked.
function Invoke-SelfTest {
	$root = Join-Path ([System.IO.Path]::GetTempPath()) "expected-skips-$([System.Guid]::NewGuid().ToString('N'))";
	try {
		$none = Join-Path $root 'none';
		[void](New-Item -ItemType Directory -Path $none -Force);
		$one = Join-Path $root 'one';
		New-ReportFixture -Directory $one -Skipped 'Suite.Skipped(row: True)';

		$cases = @(
			@{ Title = 'a listed skip passes'; Results = $one; List = 'Suite.Skipped(row: True) | docker | Why.'; Exit = 0 }
			@{ Title = 'an unlisted skip fails'; Results = $one; List = '# Suite.Skipped(row: True) | docker | Why.'; Exit = 2 }
			@{ Title = 'a skip listed for another runtime fails'; Results = $one; List = 'Suite.Skipped(row: True) | wslc | Why.'; Exit = 2 }
			@{ Title = 'another data row of a listed theory fails'; Results = $one; List = 'Suite.Skipped(row: False) | docker | Why.'; Exit = 2 }
			@{ Title = 'a line without a reason fails'; Results = $one; List = 'Suite.Skipped(row: True) | docker'; Exit = 3 }
			@{ Title = 'a run without a report fails'; Results = $none; List = ''; Exit = 4 }
		);

		$failed = 0;
		foreach ($case in $cases) {
			$list = Join-Path $root 'list.txt';
			Set-Content -Path $list -Value $case.List;
			& $PSCommandPath -Runtime docker -ResultsDirectory $case.Results -ListPath $list *> $null;
			$passed = $LASTEXITCODE -eq $case.Exit;
			if (-not $passed) {
				$failed++;
			}

			Write-Host "$(if ($passed) { 'PASS' } else { 'FAIL' }) $($case.Title) (exit $LASTEXITCODE)";
		}

		return $failed;
	}
	finally {
		Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue;
	}
}

if ($SelfTest) {
	$failures = Invoke-SelfTest;
	if ($failures -gt 0) {
		Write-Host "$failures self-test case(s) failed." -ForegroundColor Red;
		exit 1;
	}

	Write-Host 'The self-test passed.' -ForegroundColor Green;
	exit 0;
}

$repositoryRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot);
if (-not $ResultsDirectory) {
	$ResultsDirectory = Join-Path $repositoryRoot 'artifacts' 'test-results';
}

if (-not $ListPath) {
	$ListPath = Join-Path $repositoryRoot 'test' 'berth' 'expected-skips.txt';
}

if (-not $Runtime) {
	Write-Host 'Name the runtime of the test run with -Runtime.' -ForegroundColor Red;
	exit 1;
}

try {
	$expected = Read-ExpectedSkips -Path $ListPath -Runtime $Runtime;
}
catch {
	Write-Host $_.Exception.Message -ForegroundColor Red;
	exit 3;
}

try {
	$results = @(Read-TestResults -Directory $ResultsDirectory);
	if ($results.Count -eq 0) {
		throw "No test result in a *.trx report below '$ResultsDirectory'.";
	}
}
catch {
	Write-Host $_.Exception.Message -ForegroundColor Red;
	exit 4;
}

$skipped = @($results | Where-Object { $_.Skipped });
$unlisted = @($skipped | Where-Object { -not $expected.Contains($_.Name) });
Write-Host "$($results.Count) test results, $($skipped.Count) skipped, $($unlisted.Count) not listed for the runtime '$Runtime'.";

if ($unlisted.Count -gt 0) {
	$unlisted | ForEach-Object { Write-Host "  $($_.Name): $($_.Reason)" -ForegroundColor Red };
	Write-Host "Run the test, or add it to '$ListPath' with the reason." -ForegroundColor Red;
	exit 2;
}

exit 0;
