# ----------------------------------------------------------------------------------
# Copyright (c) 2026 Sailesh Bellamkonda.
# Licensed under the MIT License. See LICENSE file in the project root for full license information.
# ----------------------------------------------------------------------------------

<#
.SYNOPSIS
	Code coverage gate: compares Cobertura reports with the minimums in coverage-thresholds.json and ratchets those minimums upward.

.DESCRIPTION
	The script is dependency free (PowerShell 7, no module, no tool). It reads every <name>.cobertura.xml below -CoverageDirectory (the files the dotnet-test action writes
	when it is given 'coverage: true'; <name> is the name of the test leg) and the checked-in thresholds file, and prints one table row per package, per top-level folder of the
	package and per group of packages, with the measured line and branch coverage and the minimum.

	HOW A NUMBER IS MEASURED
	- A package is an assembly of a Cobertura report. Only the packages that the thresholds file lists are measured; a report of a test project also holds the assemblies the tests
		reference (the projects under test, the shared test library), so the thresholds file names for each package the legs that feed it ('feeds'). A package that appears in a report,
		is not listed under 'packages' and not under 'ignoredPackages' is an error: nobody decided what to do with it.
	- Files below an obj folder and generated files (patterns in 'excludePaths') do not count: source-generated code (logging, regular expressions, serializers) is not written by
		hand, and counting it would hide the figure of the code that is.
	- Lines are de-duplicated per file and line number (a line can appear under the class and under its method, and once per class of a partial type), keeping the highest hit
		count; the branches of a line are those of the entry that covers the most of them. When several legs feed a package the legs are merged the same way: a line counts as run when
		any leg ran it, but its branches are those of the single leg that covers the most of them, so branches that different legs cover are not added up.
	- The folder of a file is the first folder below the 'root' of the package ('(root)' for a file directly in it). A folder that has files in the reports and no entry in the
		thresholds file is an error, and so is an entry whose folder has no file: the file must say what to do with a new folder, and must not keep a folder that is gone.
	- A package may name 'linked' folders, source folders outside its root that its project compiles in. Their files count as '(root)'. A file below neither is an error.

	HOW THE GATE RATCHETS
	- A minimum applies when it is set: a missing or null 'branch' means the branches of that scope are not gated (use it for scopes without branches).
	- -Update raises every minimum to the measured value minus the tolerance of the file ('tolerance', percentage points, rounded down to one decimal) and never lowers one. It
		also adds the folders of a listed package that the reports have and the file lacks, so a new folder is seeded by the script that later checks it. A package is never added:
		a new package is listed by hand (with its 'root' and 'feeds'), because only a person knows which legs feed it.
	- -RatchetBaseline names the thresholds file of the base branch (CI extracts it with git show); the gate fails when a minimum of the current file is lower than the one of the
		baseline, or an entry of the baseline is gone while its package or folder still exists. A loosened gate needs a reviewed change of this script's input, not a quiet edit.

	EXIT CODE
	0 when every minimum holds and the file is consistent; 1 for any failure (a minimum missed, an unknown package or folder, a stale entry, a missing leg, a loosened ratchet).

.PARAMETER CoverageDirectory
	The directory with the *.cobertura.xml files, searched recursively. Default: artifacts/coverage below the repository root.

.PARAMETER ThresholdsPath
	The thresholds file. Default: coverage-thresholds.json at the repository root.

.PARAMETER RepositoryRoot
	The repository root. Default: two levels above this script.

.PARAMETER Update
	Raise the minimums (and add what is missing) from the measured values and write the thresholds file. Nothing is gated in this mode.

.PARAMETER RatchetBaseline
	The thresholds file of the base branch; see above.

.PARAMETER SummaryPath
	A file the table is appended to as Markdown (the job summary of GitHub Actions); defaults to the GITHUB_STEP_SUMMARY environment variable when it is set.

.PARAMETER SelfTest
	Run the checks of the script itself against generated Cobertura fixtures and exit 0 when they all hold. No other parameter is used.

.EXAMPLE
	./scripts/pwsh/Test-CoverageGate.ps1 -CoverageDirectory artifacts/coverage
	Gates the reports in artifacts/coverage against coverage-thresholds.json.

.EXAMPLE
	./scripts/pwsh/Test-CoverageGate.ps1 -CoverageDirectory artifacts/coverage -Update
	Raises the checked-in minimums to what the reports reach (minus the tolerance).
#>

[CmdletBinding()]
param(
	[string]$CoverageDirectory,
	[string]$ThresholdsPath,
	[string]$RepositoryRoot,
	[switch]$Update,
	[string]$RatchetBaseline,
	[string]$SummaryPath,
	[switch]$SelfTest
);

Set-StrictMode -Version Latest;
$ErrorActionPreference = 'Stop';

$script:RootFolderName = '(root)';

# Reads one Cobertura file. Returns package name -> file path -> (line number -> @(hits, covered branches, valid branches)).
# A class whose file is excluded is skipped without reading its lines.
function Read-Cobertura {
	param(
		[Parameter(Mandatory)][string]$Path,
		[Parameter(Mandatory)][string[]]$ExcludePaths
	)

	$packages = [System.Collections.Generic.Dictionary[string, object]]::new([System.StringComparer]::Ordinal);
	$settings = [System.Xml.XmlReaderSettings]::new();
	$settings.DtdProcessing = [System.Xml.DtdProcessing]::Ignore;
	$settings.XmlResolver = $null;
	$reader = [System.Xml.XmlReader]::Create($Path, $settings);
	try {
		$package = $null;
		$lines = $null;
		$advance = $true;
		while ($true) {
			if ($advance) {
				if (-not $reader.Read()) {
					break;
				}
			}

			$advance = $true;
			if ($reader.NodeType -eq [System.Xml.XmlNodeType]::EndElement) {
				if ($reader.Name -eq 'class') {
					$lines = $null;
				}
				elseif ($reader.Name -eq 'package') {
					$package = $null;
				}

				continue;
			}

			if ($reader.NodeType -ne [System.Xml.XmlNodeType]::Element) {
				continue;
			}

			switch ($reader.Name) {
				'package' {
					$name = $reader.GetAttribute('name');
					if (-not $packages.ContainsKey($name)) {
						$packages[$name] = [System.Collections.Generic.Dictionary[string, object]]::new([System.StringComparer]::Ordinal);
					}

					$package = $packages[$name];
				}

				'class' {
					$file = ($reader.GetAttribute('filename')).Replace('\', '/');
					if (Test-Excluded -Path $file -Patterns $ExcludePaths) {
						$reader.Skip();
						$advance = $false;
						continue;
					}

					if (-not $package.ContainsKey($file)) {
						$package[$file] = [System.Collections.Generic.Dictionary[int, int[]]]::new();
					}

					$lines = $package[$file];
				}

				'line' {
					if ($null -ne $lines) {
						$number = [int]$reader.GetAttribute('number');
						$hits = [int]$reader.GetAttribute('hits');
						$covered = 0;
						$valid = 0;
						$condition = $reader.GetAttribute('condition-coverage');
						if ($condition -and $condition -match '\((\d+)/(\d+)\)') {
							$covered = [int]$Matches[1];
							$valid = [int]$Matches[2];
						}

						Merge-Line -Lines $lines -Number $number -Hits $hits -Covered $covered -Valid $valid;
					}
				}
			}
		}
	}
	finally {
		$reader.Dispose();
	}

	return $packages;
}

# Adds a line to a file's lines, keeping the highest hit count and the entry with the most covered branches.
function Merge-Line {
	param($Lines, [int]$Number, [int]$Hits, [int]$Covered, [int]$Valid)

	$existing = $null;
	if (-not $Lines.TryGetValue($Number, [ref]$existing)) {
		$Lines[$Number] = [int[]]@($Hits, $Covered, $Valid);
		return;
	}

	if ($Hits -gt $existing[0]) {
		$existing[0] = $Hits;
	}

	if ($Covered -gt $existing[1] -or ($Covered -eq $existing[1] -and $Valid -gt $existing[2])) {
		$existing[1] = $Covered;
		$existing[2] = $Valid;
	}
}

function Test-Excluded {
	param([string]$Path, [string[]]$Patterns)

	foreach ($pattern in $Patterns) {
		if ($Path -like $pattern) {
			return $true;
		}
	}

	return $false;
}

# The folder of a file below the root of its package: the first segment, or '(root)'. A file below a linked folder is '(root)'. Returns $null for any other file.
function Get-Folder {
	param([string]$Path, [string]$Root, [string[]]$Linked)

	$marker = '/' + $Root.Trim('/') + '/';
	$index = $Path.IndexOf($marker, [System.StringComparison]::Ordinal);
	if ($index -lt 0) {
		foreach ($folder in $Linked) {
			if ($Path.Contains('/' + $folder.Trim('/') + '/', [System.StringComparison]::Ordinal)) {
				return $script:RootFolderName;
			}
		}

		return $null;
	}

	$relative = $Path.Substring($index + $marker.Length);
	$slash = $relative.IndexOf('/');
	if ($slash -lt 0) {
		return $script:RootFolderName;
	}

	return $relative.Substring(0, $slash);
}

# Sums lines and branches of the files into per-folder totals. $Files: file path -> lines (already merged over the feeds).
function Measure-Package {
	param($Files, [string]$Root, [string[]]$Linked, [System.Collections.Generic.List[string]]$Problems, [string]$Package)

	$folders = [System.Collections.Generic.SortedDictionary[string, long[]]]::new([System.StringComparer]::Ordinal);
	foreach ($file in $Files.Keys) {
		$folder = Get-Folder -Path $file -Root $Root -Linked $Linked;
		if ($null -eq $folder) {
			$Problems.Add("package ${Package}: the file '$file' is not below the root '$Root' or a linked folder of the package");
			continue;
		}

		if (-not $folders.ContainsKey($folder)) {
			$folders[$folder] = [long[]]@(0, 0, 0, 0);
		}

		$totals = $folders[$folder];
		foreach ($entry in $Files[$file].Values) {
			$totals[0] += 1;
			if ($entry[0] -gt 0) {
				$totals[1] += 1;
			}

			$totals[2] += $entry[2];
			$totals[3] += $entry[1];
		}
	}

	return $folders;
}

# Merges the lines of one package over the legs that feed it: file path -> lines.
function Merge-Feeds {
	param($Reports, [string[]]$Feeds, [string]$Package)

	$merged = [System.Collections.Generic.Dictionary[string, object]]::new([System.StringComparer]::Ordinal);
	foreach ($feed in $Feeds) {
		if (-not $Reports.ContainsKey($feed) -or -not $Reports[$feed].ContainsKey($Package)) {
			continue;
		}

		foreach ($pair in $Reports[$feed][$Package].GetEnumerator()) {
			if (-not $merged.ContainsKey($pair.Key)) {
				$merged[$pair.Key] = [System.Collections.Generic.Dictionary[int, int[]]]::new();
			}

			foreach ($line in $pair.Value.GetEnumerator()) {
				Merge-Line -Lines $merged[$pair.Key] -Number $line.Key -Hits $line.Value[0] -Covered $line.Value[1] -Valid $line.Value[2];
			}
		}
	}

	return $merged;
}

function Get-Percent {
	param([long]$Covered, [long]$Valid)

	if ($Valid -eq 0) {
		return $null;
	}

	return 100.0 * $Covered / $Valid;
}

function Format-Percent {
	param($Value)

	if ($null -eq $Value) {
		return 'n/a';
	}

	return ([double]$Value).ToString('0.0', [System.Globalization.CultureInfo]::InvariantCulture);
}

function Get-Raised {
	param($Current, $Measured, [double]$Tolerance)

	if ($null -eq $Measured) {
		return $Current;
	}

	$candidate = [math]::Floor(([double]$Measured - $Tolerance) * 10.0) / 10.0;
	if ($candidate -lt 0) {
		$candidate = 0.0;
	}

	if ($null -ne $Current -and $candidate -le [double]$Current) {
		return $Current;
	}

	return $candidate;
}

# Reads the thresholds file into plain objects.
function Read-Thresholds {
	param([string]$Path)

	if (-not (Test-Path -LiteralPath $Path)) {
		throw "The thresholds file '$Path' does not exist.";
	}

	$thresholds = Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json -AsHashtable;
	foreach ($required in @('schema', 'tolerance', 'excludePaths', 'ignoredPackages', 'packages')) {
		if (-not $thresholds.ContainsKey($required)) {
			throw "The thresholds file '$Path' has no '$required'.";
		}
	}

	if ($thresholds['schema'] -ne 1) {
		throw "The thresholds file '$Path' has schema $($thresholds['schema']); this script reads schema 1.";
	}

	if (-not $thresholds.ContainsKey('groups')) {
		$thresholds['groups'] = @{};
	}

	return $thresholds;
}

# Writes the thresholds file in a stable shape: tab indentation, CRLF line ends, a final newline and no byte order mark.
function Write-Thresholds {
	param($Thresholds, [string]$Path)

	$ordered = [ordered]@{
		schema = $Thresholds['schema'];
		tolerance = $Thresholds['tolerance'];
		excludePaths = @($Thresholds['excludePaths']);
		ignoredPackages = @($Thresholds['ignoredPackages'] | Sort-Object);
		packages = [ordered]@{};
		groups = [ordered]@{};
	};

	foreach ($name in ($Thresholds['packages'].Keys | Sort-Object)) {
		$package = $Thresholds['packages'][$name];
		$entry = [ordered]@{
			root = $package['root'];
			feeds = @($package['feeds']);
			line = $package['line'];
			branch = $package['branch'];
			folders = [ordered]@{};
		};
		if ($package.ContainsKey('linked')) {
			$entry.Insert(1, 'linked', @($package['linked']));
		}

		foreach ($folder in ($package['folders'].Keys | Sort-Object)) {
			$entry['folders'][$folder] = [ordered]@{ line = $package['folders'][$folder]['line']; branch = $package['folders'][$folder]['branch'] };
		}

		$ordered['packages'][$name] = $entry;
	}

	foreach ($name in ($Thresholds['groups'].Keys | Sort-Object)) {
		$group = $Thresholds['groups'][$name];
		$ordered['groups'][$name] = [ordered]@{ packages = @($group['packages']); line = $group['line']; branch = $group['branch'] };
	}

	$json = $ordered | ConvertTo-Json -Depth 10;
	$json = ($json -replace '(?m)^( +)', { ("`t" * ($_.Groups[1].Length / 2)) }) -replace "`r?`n", "`r`n";
	[System.IO.File]::WriteAllText($Path, $json + "`r`n", [System.Text.UTF8Encoding]::new($false));
}

# Loads every *.cobertura.xml below the directory: leg name -> package -> file -> lines.
function Read-Reports {
	param([string]$Directory, [string[]]$ExcludePaths)

	$reports = @{};
	$files = Get-ChildItem -LiteralPath $Directory -Filter '*.cobertura.xml' -Recurse -File -ErrorAction SilentlyContinue;
	foreach ($file in $files) {
		$leg = $file.Name.Substring(0, $file.Name.Length - '.cobertura.xml'.Length);
		if ($reports.ContainsKey($leg)) {
			throw "Two coverage files are named '$($file.Name)' (the second is '$($file.FullName)'); the name of a file is the name of its leg.";
		}

		$reports[$leg] = Read-Cobertura -Path $file.FullName -ExcludePaths $ExcludePaths;
	}

	return $reports;
}

# The whole gate. Returns @{ Failed = bool; Rows = list of rows; Problems = list of messages }.
function Invoke-Gate {
	param($Thresholds, $Reports, [switch]$Update, $Baseline)

	$problems = [System.Collections.Generic.List[string]]::new();
	$rows = [System.Collections.Generic.List[object]]::new();
	$tolerance = [double]$Thresholds['tolerance'];

	# Every package of a report is gated, ignored on purpose, or an error.
	$seenPackages = @{};
	foreach ($leg in $Reports.Keys) {
		foreach ($name in $Reports[$leg].Keys) {
			$seenPackages[$name] = $true;
			if (-not $Thresholds['packages'].ContainsKey($name) -and $Thresholds['ignoredPackages'] -notcontains $name) {
				if ($Update) {
					continue;
				}

				$problems.Add("the report of leg '$leg' holds the package '$name', which the thresholds file neither lists under 'packages' nor under 'ignoredPackages'");
			}
		}
	}

	$measuredPackages = @{};
	foreach ($name in ($Thresholds['packages'].Keys | Sort-Object)) {
		$package = $Thresholds['packages'][$name];
		foreach ($feed in $package['feeds']) {
			if (-not $Reports.ContainsKey($feed)) {
				$problems.Add("package ${name}: no coverage file '$feed.cobertura.xml' was found for the leg '$feed'");
			}
		}

		$files = Merge-Feeds -Reports $Reports -Feeds $package['feeds'] -Package $name;
		if ($files.Count -eq 0) {
			$problems.Add("package ${name}: the legs [$($package['feeds'] -join ', ')] hold no file of the package");
			continue;
		}

		$folders = Measure-Package -Files $files -Root $package['root'] -Linked $package['linked'] -Problems $problems -Package $name;
		$measuredPackages[$name] = $folders;

		$totals = [long[]]@(0, 0, 0, 0);
		foreach ($folder in $folders.Values) {
			for ($i = 0; $i -lt 4; $i++) {
				$totals[$i] += $folder[$i];
			}
		}

		if ($Update) {
			$package['line'] = Get-Raised -Current $package['line'] -Measured (Get-Percent $totals[1] $totals[0]) -Tolerance $tolerance;
			$package['branch'] = Get-Raised -Current $package['branch'] -Measured (Get-Percent $totals[3] $totals[2]) -Tolerance $tolerance;
		}

		$rows.Add((New-Row -Scope $name -Totals $totals -Package $package -Problems $problems));

		foreach ($folderName in $folders.Keys) {
			if (-not $package['folders'].ContainsKey($folderName)) {
				if ($Update) {
					$package['folders'][$folderName] = @{ line = 0.0; branch = $null };
				}
				else {
					$problems.Add("package ${name}: the folder '$folderName' has files in the reports and no entry in the thresholds file");
					continue;
				}
			}

			$entry = $package['folders'][$folderName];
			$folderTotals = $folders[$folderName];
			if ($Update) {
				$entry['line'] = Get-Raised -Current $entry['line'] -Measured (Get-Percent $folderTotals[1] $folderTotals[0]) -Tolerance $tolerance;
				$entry['branch'] = Get-Raised -Current $entry['branch'] -Measured (Get-Percent $folderTotals[3] $folderTotals[2]) -Tolerance $tolerance;
			}

			$rows.Add((New-Row -Scope "  $name / $folderName" -Totals $folderTotals -Package $entry -Problems $problems));
		}

		foreach ($folderName in @($package['folders'].Keys)) {
			if (-not $folders.ContainsKey($folderName)) {
				$problems.Add("package ${name}: the thresholds file has an entry for the folder '$folderName', which has no file in the reports");
			}
		}
	}

	foreach ($groupName in ($Thresholds['groups'].Keys | Sort-Object)) {
		$group = $Thresholds['groups'][$groupName];
		$totals = [long[]]@(0, 0, 0, 0);
		foreach ($member in $group['packages']) {
			if (-not $measuredPackages.ContainsKey($member)) {
				$problems.Add("group ${groupName}: the package '$member' was not measured");
				continue;
			}

			foreach ($folder in $measuredPackages[$member].Values) {
				for ($i = 0; $i -lt 4; $i++) {
					$totals[$i] += $folder[$i];
				}
			}
		}

		if ($Update) {
			$group['line'] = Get-Raised -Current $group['line'] -Measured (Get-Percent $totals[1] $totals[0]) -Tolerance $tolerance;
			$group['branch'] = Get-Raised -Current $group['branch'] -Measured (Get-Percent $totals[3] $totals[2]) -Tolerance $tolerance;
		}

		$rows.Add((New-Row -Scope "group $groupName" -Totals $totals -Package $group -Problems $problems));
	}

	if ($null -ne $Baseline) {
		Compare-Baseline -Current $Thresholds -Baseline $Baseline -MeasuredPackages $measuredPackages -Problems $problems;
	}

	return @{ Rows = $rows; Problems = $problems };
}

# One table row: the measured numbers against the minimums; a miss is recorded as a problem.
function New-Row {
	param([string]$Scope, [long[]]$Totals, $Package, $Problems)

	$line = Get-Percent $Totals[1] $Totals[0];
	$branch = Get-Percent $Totals[3] $Totals[2];
	$minLine = if ($Package.ContainsKey('line')) { $Package['line'] } else { $null };
	$minBranch = if ($Package.ContainsKey('branch')) { $Package['branch'] } else { $null };
	$status = 'ok';

	if ($null -ne $minLine -and ($null -eq $line -or $line -lt [double]$minLine)) {
		$status = 'FAIL';
		$Problems.Add("$($Scope.Trim()): line coverage $(Format-Percent $line) is below the minimum $(Format-Percent $minLine)");
	}

	if ($null -ne $minBranch) {
		if ($null -eq $branch) {
			$status = 'FAIL';
			$Problems.Add("$($Scope.Trim()): the minimum branch coverage $(Format-Percent $minBranch) is set, but the scope has no branches; remove the minimum");
		}
		elseif ($branch -lt [double]$minBranch) {
			$status = 'FAIL';
			$Problems.Add("$($Scope.Trim()): branch coverage $(Format-Percent $branch) is below the minimum $(Format-Percent $minBranch)");
		}
	}

	return [pscustomobject]@{
		Scope = $Scope;
		Lines = "$($Totals[1])/$($Totals[0])";
		Line = Format-Percent $line;
		MinLine = Format-Percent $minLine;
		Branches = "$($Totals[3])/$($Totals[2])";
		Branch = Format-Percent $branch;
		MinBranch = Format-Percent $minBranch;
		Status = $status;
	};
}

# The ratchet: no minimum of the current file is lower than the baseline's; no baseline entry is gone while its package or folder still exists.
function Compare-Baseline {
	param($Current, $Baseline, $MeasuredPackages, $Problems)

	function Test-NotLower {
		param([string]$Scope, [string]$Metric, $Now, $Before)

		if ($null -eq $Before) {
			return;
		}

		if ($null -eq $Now -or [double]$Now -lt [double]$Before) {
			$Problems.Add("ratchet: ${Scope}: the $Metric minimum is $(Format-Percent $Now), lower than $(Format-Percent $Before) in the baseline");
		}
	}

	foreach ($name in $Baseline['packages'].Keys) {
		$before = $Baseline['packages'][$name];
		if (-not $Current['packages'].ContainsKey($name)) {
			if ($MeasuredPackages.ContainsKey($name)) {
				$Problems.Add("ratchet: the package '$name' is gone from the thresholds file but is still measured");
			}

			continue;
		}

		$now = $Current['packages'][$name];
		Test-NotLower -Scope $name -Metric 'line' -Now $now['line'] -Before $before['line'];
		Test-NotLower -Scope $name -Metric 'branch' -Now $now['branch'] -Before $before['branch'];
		foreach ($folder in $before['folders'].Keys) {
			if (-not $now['folders'].ContainsKey($folder)) {
				if ($MeasuredPackages.ContainsKey($name) -and $MeasuredPackages[$name].ContainsKey($folder)) {
					$Problems.Add("ratchet: ${name}: the folder '$folder' is gone from the thresholds file but still has files in the reports");
				}

				continue;
			}

			Test-NotLower -Scope "$name / $folder" -Metric 'line' -Now $now['folders'][$folder]['line'] -Before $before['folders'][$folder]['line'];
			Test-NotLower -Scope "$name / $folder" -Metric 'branch' -Now $now['folders'][$folder]['branch'] -Before $before['folders'][$folder]['branch'];
		}
	}

	foreach ($name in $Baseline['groups'].Keys) {
		if (-not $Current['groups'].ContainsKey($name)) {
			$Problems.Add("ratchet: the group '$name' is gone from the thresholds file");
			continue;
		}

		Test-NotLower -Scope "group $name" -Metric 'line' -Now $Current['groups'][$name]['line'] -Before $Baseline['groups'][$name]['line'];
		Test-NotLower -Scope "group $name" -Metric 'branch' -Now $Current['groups'][$name]['branch'] -Before $Baseline['groups'][$name]['branch'];
	}
}

function Write-Table {
	param($Rows, [string]$MarkdownPath)

	$text = $Rows | Format-Table -AutoSize -Property @(
		@{ Label = 'Scope'; Expression = { $_.Scope } },
		@{ Label = 'Lines'; Expression = { $_.Lines }; Alignment = 'Right' },
		@{ Label = 'Line %'; Expression = { $_.Line }; Alignment = 'Right' },
		@{ Label = 'Min'; Expression = { $_.MinLine }; Alignment = 'Right' },
		@{ Label = 'Branches'; Expression = { $_.Branches }; Alignment = 'Right' },
		@{ Label = 'Branch %'; Expression = { $_.Branch }; Alignment = 'Right' },
		@{ Label = 'Min'; Expression = { $_.MinBranch }; Alignment = 'Right' },
		@{ Label = 'Status'; Expression = { $_.Status } }
	) | Out-String -Width 200;
	Write-Host $text;

	if ($MarkdownPath) {
		$markdown = [System.Collections.Generic.List[string]]::new();
		$markdown.Add('### Coverage gate');
		$markdown.Add('');
		$markdown.Add('| Scope | Lines | Line % | Min | Branches | Branch % | Min | Status |');
		$markdown.Add('|---|---:|---:|---:|---:|---:|---:|---|');
		foreach ($row in $Rows) {
			$markdown.Add("| $($row.Scope.TrimStart()) | $($row.Lines) | $($row.Line) | $($row.MinLine) | $($row.Branches) | $($row.Branch) | $($row.MinBranch) | $($row.Status) |");
		}

		$markdown.Add('');
		Add-Content -LiteralPath $MarkdownPath -Value $markdown;
	}
}

# ------------------------------------------------------------------------------------------------ self test

# Writes a Cobertura file for the fixtures. $Packages: name -> list of @{ File; Lines = list of @(number, hits, covered, valid) }.
function New-CoberturaFixture {
	param([string]$Path, $Packages)

	$xml = [System.Text.StringBuilder]::new();
	[void]$xml.AppendLine('<?xml version="1.0" encoding="utf-8"?>');
	[void]$xml.AppendLine('<!DOCTYPE coverage SYSTEM "http://cobertura.sourceforge.net/xml/coverage-04.dtd">');
	[void]$xml.AppendLine('<coverage line-rate="0" branch-rate="0" version="1.9" timestamp="0"><packages>');
	foreach ($name in $Packages.Keys) {
		[void]$xml.AppendLine("<package name=`"$name`"><classes>");
		foreach ($entry in $Packages[$name]) {
			[void]$xml.AppendLine("<class name=`"C`" filename=`"$($entry.File)`"><methods /><lines>");
			foreach ($line in $entry.Lines) {
				$condition = '';
				if ($line[3] -gt 0) {
					$condition = " branch=`"true`" condition-coverage=`"50% ($($line[2])/$($line[3]))`"";
				}

				[void]$xml.AppendLine("<line number=`"$($line[0])`" hits=`"$($line[1])`"$condition />");
			}

			[void]$xml.AppendLine('</lines></class>');
		}

		[void]$xml.AppendLine('</classes></package>');
	}

	[void]$xml.AppendLine('</packages></coverage>');
	[System.IO.File]::WriteAllText($Path, $xml.ToString(), [System.Text.UTF8Encoding]::new($false));
}

function New-FixtureThresholds {
	param($Line = 50.0, $Branch = 50.0, $FolderLine = 50.0)

	return @{
		schema = 1;
		tolerance = 1.0;
		excludePaths = @('*/obj/*', '*.g.cs');
		ignoredPackages = @('Other.Assembly');
		packages = @{
			'Acme.Lib' = @{
				root = 'src/lib';
				feeds = @('leg-a');
				line = $Line;
				branch = $Branch;
				folders = @{
					'Alpha' = @{ line = $FolderLine; branch = $null };
					'(root)' = @{ line = $FolderLine; branch = $null };
				};
			};
		};
		groups = @{};
	};
}

function Invoke-SelfTest {
	$results = [System.Collections.Generic.List[string]]::new();
	$failed = 0;
	$work = Join-Path ([System.IO.Path]::GetTempPath()) ('coverage-gate-selftest-' + [guid]::NewGuid().ToString('N'));
	[void](New-Item -ItemType Directory -Path $work);
	try {
		# Alpha: 4 lines, 3 hit (75 percent), 2 of 4 branches. (root): 2 lines, 1 hit (50 percent). The generated file and the obj file must not count.
		$legA = @{
			'Acme.Lib' = @(
				@{ File = '/_/src/lib/Alpha/One.cs'; Lines = @(@(1, 1, 0, 0), @(2, 1, 1, 2), @(3, 0, 0, 0), @(4, 2, 1, 2)) },
				@{ File = '/_/src/lib/Alpha/One.cs'; Lines = @(,@(3, 5, 0, 0)) },
				@{ File = '/_/src/lib/Top.cs'; Lines = @(@(1, 1, 0, 0), @(2, 0, 0, 0)) },
				@{ File = '/_/src/lib/Alpha/obj/Release/Gen.cs'; Lines = @(@(1, 0, 0, 0), @(2, 0, 0, 0), @(3, 0, 0, 0)) },
				@{ File = '/_/src/lib/Alpha/Thing.g.cs'; Lines = @(,@(1, 0, 0, 0)) }
			);
			'Other.Assembly' = @(@{ File = '/_/src/other/Other.cs'; Lines = @(,@(1, 0, 0, 0)) });
		};

		$cases = @(
			@{ Name = 'measures with de-duplication and exclusion'; Expect = 'pass'; Check = { param($r) ($r.Rows | Where-Object { $_.Scope.Trim() -eq 'Acme.Lib / Alpha' }).Lines -eq '4/4' } },
			@{ Name = 'a minimum above the measure fails'; Thresholds = (New-FixtureThresholds -Line 90.0); Expect = 'fail'; Message = 'below the minimum' },
			@{ Name = 'a folder without an entry is an error'; Mutate = { param($t) $t['packages']['Acme.Lib']['folders'].Remove('Alpha') }; Expect = 'fail'; Message = "the folder 'Alpha' has files in the reports" },
			@{ Name = 'an entry without a folder is an error'; Mutate = { param($t) $t['packages']['Acme.Lib']['folders']['Gone'] = @{ line = 1.0; branch = $null } }; Expect = 'fail'; Message = "the folder 'Gone'" },
			@{ Name = 'an unknown package is an error'; Mutate = { param($t) $t['ignoredPackages'] = @() }; Expect = 'fail'; Message = "holds the package 'Other.Assembly'" },
			@{ Name = 'a missing leg is an error'; Mutate = { param($t) $t['packages']['Acme.Lib']['feeds'] = @('leg-missing') }; Expect = 'fail'; Message = "no coverage file 'leg-missing.cobertura.xml'" },
			@{ Name = 'a branch minimum on a scope without branches is an error'; Mutate = { param($t) $t['packages']['Acme.Lib']['folders']['(root)']['branch'] = 10.0 }; Expect = 'fail'; Message = 'has no branches' },
			@{ Name = 'a file outside the root is an error'; Mutate = { param($t) $t['packages']['Acme.Lib']['root'] = 'src/elsewhere' }; Expect = 'fail'; Message = 'is not below the root' },
			@{ Name = 'a file of a linked folder counts as (root)'; Source = '/_/src/shared/Shared.cs'; Mutate = { param($t) $t['packages']['Acme.Lib']['linked'] = @('src/shared') }; Expect = 'pass'; Check = { param($r) ($r.Rows | Where-Object { $_.Scope.Trim() -eq 'Acme.Lib / (root)' }).Lines -eq '3/4' } },
			@{ Name = 'a file outside the root and the linked folders is an error'; Source = '/_/src/stray/Stray.cs'; Mutate = { param($t) $t['packages']['Acme.Lib']['linked'] = @('src/shared') }; Expect = 'fail'; Message = "src/stray/Stray.cs' is not below the root" }
		);

		foreach ($case in $cases) {
			$directory = Join-Path $work ([guid]::NewGuid().ToString('N'));
			[void](New-Item -ItemType Directory -Path $directory);
			$packages = $legA;
			if ($case.ContainsKey('Source')) {
				# One more file of the package, with two lines that both ran.
				$packages = $legA.Clone();
				$packages['Acme.Lib'] = @($legA['Acme.Lib']) + @{ File = $case['Source']; Lines = @(@(1, 1, 0, 0), @(2, 1, 0, 0)) };
			}

			New-CoberturaFixture -Path (Join-Path $directory 'leg-a.cobertura.xml') -Packages $packages;
			$thresholds = if ($case.ContainsKey('Thresholds')) { $case['Thresholds'] } else { New-FixtureThresholds };
			if ($case.ContainsKey('Mutate')) {
				& $case['Mutate'] $thresholds;
			}

			$reports = Read-Reports -Directory $directory -ExcludePaths $thresholds['excludePaths'];
			$outcome = Invoke-Gate -Thresholds $thresholds -Reports $reports;
			$problems = @($outcome.Problems);
			$ok = if ($case['Expect'] -eq 'pass') { $problems.Count -eq 0 } else { $problems.Count -gt 0 -and (-not $case.ContainsKey('Message') -or @($problems | Where-Object { $_ -like "*$($case['Message'])*" }).Count -gt 0) };
			if ($ok -and $case.ContainsKey('Check')) {
				$ok = & $case['Check'] $outcome;
			}

			$results.Add("$(if ($ok) { 'ok  ' } else { 'FAIL' }) $($case['Name'])");
			if (-not $ok) {
				$failed++;
				$problems | ForEach-Object { $results.Add("       $_") };
			}
		}

		# Update: raises to measure minus tolerance, adds a folder, never lowers.
		$directory = Join-Path $work 'update';
		[void](New-Item -ItemType Directory -Path $directory);
		New-CoberturaFixture -Path (Join-Path $directory 'leg-a.cobertura.xml') -Packages $legA;
		$thresholds = New-FixtureThresholds -Line 10.0 -Branch 10.0 -FolderLine 99.0;
		$thresholds['packages']['Acme.Lib']['folders'].Remove('(root)');
		$reports = Read-Reports -Directory $directory -ExcludePaths $thresholds['excludePaths'];
		[void](Invoke-Gate -Thresholds $thresholds -Reports $reports -Update);
		$package = $thresholds['packages']['Acme.Lib'];
		# Package: 5 of 6 lines (83.3), 2 of 4 branches (50.0); tolerance 1.0 -> 82.3 and 49.0. The folder Alpha was at 99.0 (above the measure) and stays. (root) is added: 50.0 -> 49.0.
		$checks = @(
			@{ Name = 'update raises the package line minimum to the measure minus the tolerance'; Ok = ([math]::Abs([double]$package['line'] - 82.3) -lt 0.001) },
			@{ Name = 'update raises the package branch minimum'; Ok = ([math]::Abs([double]$package['branch'] - 49.0) -lt 0.001) },
			@{ Name = 'update never lowers a minimum'; Ok = ([double]$package['folders']['Alpha']['line'] -eq 99.0) },
			@{ Name = 'update adds a folder of the reports'; Ok = ($package['folders'].ContainsKey('(root)') -and [math]::Abs([double]$package['folders']['(root)']['line'] - 49.0) -lt 0.001) }
		);
		foreach ($check in $checks) {
			$results.Add("$(if ($check.Ok) { 'ok  ' } else { 'FAIL' }) $($check.Name)");
			if (-not $check.Ok) {
				$failed++;
			}
		}

		# The written file reads back and passes against the same reports.
		$written = Join-Path $work 'written.json';
		$thresholds['packages']['Acme.Lib']['linked'] = @('src/shared');
		Write-Thresholds -Thresholds $thresholds -Path $written;
		$readBack = Read-Thresholds -Path $written;
		$ok = @($readBack['packages']['Acme.Lib']['linked']) -contains 'src/shared';
		$results.Add("$(if ($ok) { 'ok  ' } else { 'FAIL' }) the written thresholds file keeps the linked folders");
		if (-not $ok) {
			$failed++;
		}

		$roundTrip = Invoke-Gate -Thresholds $readBack -Reports $reports;
		$ok = @($roundTrip.Problems).Count -eq 0;
		$results.Add("$(if ($ok) { 'ok  ' } else { 'FAIL' }) the written thresholds file reads back and passes against the same reports");
		if (-not $ok) {
			$failed++;
			@($roundTrip.Problems) | ForEach-Object { $results.Add("       $_") };
		}

		$bytes = [System.IO.File]::ReadAllBytes($written);
		$text = [System.Text.Encoding]::UTF8.GetString($bytes);
		$ok = $text.Contains("`r`n") -and -not ($text -match "(?<!`r)`n") -and -not ($text -match '(?m)^ ') -and $text.EndsWith("`r`n") -and $bytes[0] -ne 0xEF;
		$results.Add("$(if ($ok) { 'ok  ' } else { 'FAIL' }) the written file has CRLF line ends, tab indentation, a final newline and no byte order mark");
		if (-not $ok) {
			$failed++;
		}

		# Ratchet: a lower minimum than the baseline's is an error; a higher one is not; a removed entry of a folder that still exists is an error.
		$baseline = New-FixtureThresholds -Line 60.0 -Branch 40.0 -FolderLine 40.0;
		$current = New-FixtureThresholds -Line 55.0 -Branch 40.0 -FolderLine 45.0;
		$current['packages']['Acme.Lib']['folders'].Remove('(root)');
		$directory = Join-Path $work 'ratchet';
		[void](New-Item -ItemType Directory -Path $directory);
		New-CoberturaFixture -Path (Join-Path $directory 'leg-a.cobertura.xml') -Packages $legA;
		$reports = Read-Reports -Directory $directory -ExcludePaths $current['excludePaths'];
		$ratchet = Invoke-Gate -Thresholds $current -Reports $reports -Baseline $baseline;
		$messages = @($ratchet.Problems);
		$checks = @(
			@{ Name = 'ratchet: a lower package minimum than the baseline is an error'; Ok = (@($messages | Where-Object { $_ -like "ratchet: Acme.Lib: the line minimum is 55.0, lower than 60.0*" }).Count -eq 1) },
			@{ Name = 'ratchet: a higher folder minimum is accepted'; Ok = (@($messages | Where-Object { $_ -like 'ratchet: Acme.Lib / Alpha*' }).Count -eq 0) },
			@{ Name = 'ratchet: dropping a folder that still has files is an error'; Ok = (@($messages | Where-Object { $_ -like "*the folder '(root)' is gone*" }).Count -eq 1) }
		);
		foreach ($check in $checks) {
			$results.Add("$(if ($check.Ok) { 'ok  ' } else { 'FAIL' }) $($check.Name)");
			if (-not $check.Ok) {
				$failed++;
				$messages | ForEach-Object { $results.Add("       $_") };
			}
		}
	}
	finally {
		Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue;
	}

	$results | ForEach-Object { Write-Host $_ };
	Write-Host "";
	Write-Host "$($results.Count - $failed) of $($results.Count) self-test lines passed" -ForegroundColor $(if ($failed -eq 0) { 'Green' } else { 'Red' });
	return $failed;
}

# ------------------------------------------------------------------------------------------------ main

if ($SelfTest) {
	$failures = Invoke-SelfTest;
	exit $(if ($failures -eq 0) { 0 } else { 1 });
}

if (-not $RepositoryRoot) {
	$RepositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path;
}

if (-not $ThresholdsPath) {
	$ThresholdsPath = Join-Path $RepositoryRoot 'coverage-thresholds.json';
}

if (-not $CoverageDirectory) {
	$CoverageDirectory = Join-Path $RepositoryRoot 'artifacts/coverage';
}

if (-not $SummaryPath -and $env:GITHUB_STEP_SUMMARY) {
	$SummaryPath = $env:GITHUB_STEP_SUMMARY;
}

if (-not (Test-Path -LiteralPath $CoverageDirectory)) {
	Write-Host "The coverage directory '$CoverageDirectory' does not exist." -ForegroundColor Red;
	exit 1;
}

$thresholds = Read-Thresholds -Path $ThresholdsPath;
$baseline = $null;
if ($RatchetBaseline) {
	$baseline = Read-Thresholds -Path $RatchetBaseline;
}

$reports = Read-Reports -Directory $CoverageDirectory -ExcludePaths $thresholds['excludePaths'];
Write-Host "Read $($reports.Count) coverage file(s): $((@($reports.Keys) | Sort-Object) -join ', ')";

if ($Update) {
	$outcome = Invoke-Gate -Thresholds $thresholds -Reports $reports -Update;
	Write-Table -Rows $outcome.Rows -MarkdownPath $null;
	$blocking = @($outcome.Problems | Where-Object { $_ -notlike '*below the minimum*' -and $_ -notlike '*is set, but the scope has no branches*' });
	if ($blocking.Count -gt 0) {
		$blocking | ForEach-Object { Write-Host "  $_" -ForegroundColor Red };
		Write-Host 'The thresholds file was not written.' -ForegroundColor Red;
		exit 1;
	}

	Write-Thresholds -Thresholds $thresholds -Path $ThresholdsPath;
	Write-Host "Wrote $ThresholdsPath" -ForegroundColor Green;
	exit 0;
}

$outcome = Invoke-Gate -Thresholds $thresholds -Reports $reports -Baseline $baseline;
Write-Table -Rows $outcome.Rows -MarkdownPath $SummaryPath;
if ($outcome.Problems.Count -gt 0) {
	Write-Host "Coverage gate FAILED:" -ForegroundColor Red;
	$outcome.Problems | ForEach-Object { Write-Host "  $_" -ForegroundColor Red };
	if ($SummaryPath) {
		Add-Content -LiteralPath $SummaryPath -Value (@('', 'Coverage gate failed:', '') + @($outcome.Problems | ForEach-Object { "- $_" }) + @(''));
	}

	exit 1;
}

Write-Host "Coverage gate passed." -ForegroundColor Green;
exit 0;
