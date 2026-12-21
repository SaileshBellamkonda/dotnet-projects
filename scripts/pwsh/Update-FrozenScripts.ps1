# ----------------------------------------------------------------------------------
# Copyright (c) 2026 Sailesh Bellamkonda.
# Licensed under the MIT License. See LICENSE file in the project root for full license information.
# ----------------------------------------------------------------------------------

<#
.SYNOPSIS
	Frozen scripts: lists the database scripts with their hashes in a manifest, and checks that none of the listed ones changed.

.DESCRIPTION
	database/postgresql/frozen-scripts.json says which scripts are frozen. The architecture test FrozenScriptRuleTests judges the scripts against it once the manifest is
	marked frozen; this script writes the manifest. Run it:

	- Before every commit that adds a database script: no switch. It lists the new scripts; commit the manifest together with them.
	- Once, before the first stable release: -Freeze. It marks the manifest frozen and lists every script.

	THE HASH
	The SHA-256, in upper-case hex, of the UTF-8 text of the script with a byte-order mark removed and CRLF turned into LF, so that it does not depend on the line ends of
	the checkout. FrozenScriptRules of test/architecture computes the same value. The keys of the manifest are <schema>/<file> below database/postgresql, in ordinal order.

	WHAT IS NEVER DONE
	A hash that is listed is never rewritten. A listed script that changed or vanished is named and the run exits 1 without writing: a listed script is fixed by a new
	numbered script.

	AGAINST A BASE BRANCH
	The manifest alone cannot show an edit that also rewrote or dropped its entry. With -BaselinePath, the manifest of the base branch, every entry of it must still be
	there with the same hash. CI does this for a pull request.

	EXIT CODE
	0 when the manifest is right (or was written); 1 when a listed script changed or vanished, when an entry of the baseline changed or vanished, when no switch is given
	and the manifest is not frozen, or, with -Check, when the manifest would change.

.PARAMETER Freeze
	Mark the manifest frozen and list every script. Use it for the first stable release; repeated on a frozen manifest it is the same as no switch.

.PARAMETER Check
	Write nothing; print what would change and exit 1 when anything would.

.PARAMETER ManifestPath
	The manifest. Default: database/postgresql/frozen-scripts.json at the repository root.

.PARAMETER ScriptRoot
	The folder with one folder of *.pgsql scripts per schema. Default: database/postgresql at the repository root.

.PARAMETER BaselinePath
	The manifest of the base branch to compare with. Default: none. A file that does not exist is an error.

.PARAMETER SelfTest
	Run the checks of the script itself against temporary script trees, and exit 0 when they all hold.

.EXAMPLE
	./scripts/pwsh/Update-FrozenScripts.ps1 -Freeze
	Freezes the manifest at the stable release.

.EXAMPLE
	./scripts/pwsh/Update-FrozenScripts.ps1 -Check
	Prints the scripts that a frozen manifest does not list yet.
#>

[CmdletBinding()]
param(
	[switch]$Freeze,
	[switch]$Check,
	[string]$ManifestPath,
	[string]$ScriptRoot,
	[string]$BaselinePath,
	[switch]$SelfTest
);

Set-StrictMode -Version Latest;
$ErrorActionPreference = 'Stop';

$utf8 = [System.Text.UTF8Encoding]::new($false);

# The hash of a script text: SHA-256 of the UTF-8 bytes without a byte-order mark and with LF line ends, in upper-case hex.
function Get-TextHash {
	param([Parameter(Mandatory)][AllowEmptyString()][string]$Text)

	$normalized = $Text.TrimStart([char]0xFEFF).Replace("`r`n", "`n");
	$bytes = [System.Security.Cryptography.SHA256]::HashData($utf8.GetBytes($normalized));

	return [System.Convert]::ToHexString($bytes);
}

function New-OrdinalMap {
	return [System.Collections.Generic.SortedDictionary[string, string]]::new([System.StringComparer]::Ordinal);
}

# The hash of every script of every schema folder, by <schema>/<file>, or <schema>/full/<file> for a full-install script.
function Get-ScriptHashes {
	param([Parameter(Mandatory)][string]$Root)

	$hashes = New-OrdinalMap;
	foreach ($folder in Get-ChildItem -LiteralPath $Root -Directory) {
		$sources = @(@{ Path = $folder.FullName; Prefix = $folder.Name });
		$full = Join-Path $folder.FullName 'full';
		if (Test-Path -LiteralPath $full -PathType Container) {
			$sources += @{ Path = $full; Prefix = "$($folder.Name)/full" };
		}

		foreach ($source in $sources) {
			foreach ($file in Get-ChildItem -LiteralPath $source.Path -File -Filter '*.pgsql') {
				$hashes["$($source.Prefix)/$($file.Name)"] = Get-TextHash -Text ([System.IO.File]::ReadAllText($file.FullName, $utf8));
			}
		}
	}

	return $hashes;
}

# The manifest as it stands: the frozen switch and the listed hashes. A missing file reads as an unfrozen, empty manifest.
function Read-Manifest {
	param([Parameter(Mandatory)][string]$Path)

	$scripts = New-OrdinalMap;
	if (-not (Test-Path -LiteralPath $Path)) {
		return [pscustomobject]@{ Exists = $false; Frozen = $false; Scripts = $scripts };
	}

	$document = Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json -AsHashtable;
	if ($document -isnot [System.Collections.IDictionary] -or $document['frozen'] -isnot [bool] -or $document['scripts'] -isnot [System.Collections.IDictionary]) {
		throw "'$Path' is not a manifest: it needs a boolean 'frozen' and an object 'scripts'.";
	}

	foreach ($key in $document['scripts'].Keys) {
		$scripts[[string]$key] = [string]$document['scripts'][$key];
	}

	return [pscustomobject]@{ Exists = $true; Frozen = [bool]$document['frozen']; Scripts = $scripts };
}

# The text of a manifest: tab indentation, CRLF, a final newline, keys in ordinal order (the form of the other tracked JSON files).
function Format-Manifest {
	param(
		[Parameter(Mandatory)][bool]$Frozen,
		[Parameter(Mandatory)]$Scripts
	)

	$lines = [System.Collections.Generic.List[string]]::new();
	$lines.Add('{');
	$lines.Add("`t`"frozen`": $(if ($Frozen) { 'true' } else { 'false' }),");
	if ($Scripts.Count -eq 0) {
		$lines.Add("`t`"scripts`": {}");
	}
	else {
		$lines.Add("`t`"scripts`": {");
		$entries = @($Scripts.GetEnumerator() | ForEach-Object { "`t`t$(ConvertTo-Json -InputObject $_.Key -Compress): $(ConvertTo-Json -InputObject $_.Value -Compress)" });
		$lines.Add(($entries -join ",`r`n"));
		$lines.Add("`t}");
	}

	$lines.Add('}');

	return ($lines -join "`r`n") + "`r`n";
}

# The entries of the baseline manifest that the manifest dropped or gave another hash.
function Get-BaselineProblems {
	param(
		[Parameter(Mandatory)]$Manifest,
		[Parameter(Mandatory)][string]$Path
	)

	if (-not (Test-Path -LiteralPath $Path)) {
		throw "The baseline manifest '$Path' does not exist.";
	}

	$baseline = Read-Manifest -Path $Path;
	foreach ($script in $baseline.Scripts.Keys) {
		if (-not $Manifest.Scripts.ContainsKey($script)) {
			"$script is listed on the base branch and was dropped from the manifest: restore the script and its entry";
		}
		elseif ($Manifest.Scripts[$script] -cne $baseline.Scripts[$script]) {
			"the hash of $script differs from the base branch: restore the script and its entry, and fix it with a new numbered script";
		}
	}
}

# What a run does to the manifest: the problems (a listed script changed or vanished), the scripts it adds, and the text it would write.
function Resolve-Update {
	param(
		[Parameter(Mandatory)]$Manifest,
		[Parameter(Mandatory)]$Hashes,
		[Parameter(Mandatory)][bool]$FreezeNow
	)

	$problems = [System.Collections.Generic.List[string]]::new();
	$added = [System.Collections.Generic.List[string]]::new();

	foreach ($path in $Manifest.Scripts.Keys) {
		if (-not $Hashes.ContainsKey($path)) {
			$problems.Add("$path was removed, but the manifest lists it as published: restore it and fix it with a new numbered script");
		}
		elseif ($Hashes[$path] -cne $Manifest.Scripts[$path]) {
			$problems.Add("$path was changed after it was published: restore it and fix it with a new numbered script");
		}
	}

	if (-not $FreezeNow -and -not $Manifest.Frozen) {
		$problems.Add('the manifest is not frozen: run this script with -Freeze for the stable release');
	}

	$scripts = New-OrdinalMap;
	foreach ($path in $Manifest.Scripts.Keys) {
		$scripts[$path] = $Manifest.Scripts[$path];
	}

	foreach ($path in $Hashes.Keys) {
		if (-not $scripts.ContainsKey($path)) {
			$scripts[$path] = $Hashes[$path];
			$added.Add($path);
		}
	}

	$frozen = $FreezeNow -or $Manifest.Frozen;
	$text = Format-Manifest -Frozen $frozen -Scripts $scripts;

	return [pscustomobject]@{
		Problems = $problems;
		Added = $added;
		Frozen = $frozen;
		Text = $text;
		Changes = ($problems.Count -eq 0) -and (-not $Manifest.Exists -or $added.Count -gt 0 -or $frozen -ne $Manifest.Frozen);
	};
}

# Runs one update and returns the exit code: 0 when the manifest is right or was written, 1 on a problem or, with -CheckOnly, a pending change.
function Invoke-Update {
	param(
		[Parameter(Mandatory)][string]$Manifest,
		[Parameter(Mandatory)][string]$Root,
		[bool]$FreezeNow,
		[bool]$CheckOnly,
		[string]$Baseline
	)

	$current = Read-Manifest -Path $Manifest;
	$plan = Resolve-Update -Manifest $current -Hashes (Get-ScriptHashes -Root $Root) -FreezeNow $FreezeNow;
	$problems = @($plan.Problems);
	if ($Baseline) {
		$problems += @(Get-BaselineProblems -Manifest $current -Path $Baseline);
	}

	foreach ($problem in $problems) {
		Write-Host "::error title=Frozen scripts::$problem";
	}

	if ($problems.Count -gt 0) {
		return 1;
	}

	foreach ($path in $plan.Added) {
		Write-Host "$(if ($CheckOnly) { 'would list' } else { 'listed' }) $path";
	}

	if ($plan.Frozen -ne $current.Frozen) {
		Write-Host "$(if ($CheckOnly) { 'would mark' } else { 'marked' }) the manifest frozen";
	}

	if (-not $plan.Changes) {
		Write-Host 'The manifest is up to date.';
		return 0;
	}

	if ($CheckOnly) {
		return 1;
	}

	[System.IO.File]::WriteAllBytes($Manifest, $utf8.GetBytes($plan.Text));

	return 0;
}

function New-ScriptTree {
	param([Parameter(Mandatory)][hashtable]$Scripts)

	$root = Join-Path ([System.IO.Path]::GetTempPath()) "frozen-scripts-$([guid]::NewGuid().ToString('N'))";
	foreach ($path in $Scripts.Keys) {
		$file = Join-Path $root $path;
		New-Item -ItemType Directory -Force -Path (Split-Path -Parent $file) | Out-Null;
		[System.IO.File]::WriteAllBytes($file, $utf8.GetBytes($Scripts[$path]));
	}

	return $root;
}

function Invoke-SelfTest {
	$state = @{ Failed = 0 };
	$report = {
		param([string]$Label, [bool]$Held)
		if ($Held) {
			Write-Host "ok   $Label";
		}
		else {
			Write-Host "FAIL $Label";
			$state.Failed++;
		}
	};

	$core = "-- Core`r`nCREATE SCHEMA IF NOT EXISTS core;`r`n";
	$logging = "-- Logging`r`nCREATE SCHEMA IF NOT EXISTS logging;`r`n";
	$root = New-ScriptTree -Scripts @{ 'core/00001-baseline.pgsql' = $core; 'logging/00001-baseline.pgsql' = $logging };
	$manifest = Join-Path $root 'frozen-scripts.json';
	# Several cases expect a problem. Its ::error line stays out of the log, where a CI runner would raise a failure annotation for it.
	$update = {
		param([bool]$FreezeNow, [bool]$CheckOnly)
		Invoke-Update -Manifest $manifest -Root $root -FreezeNow $FreezeNow -CheckOnly $CheckOnly 6>$null;
	};

	try {
		& $report 'the hash of abc is the known SHA-256' ((Get-TextHash -Text 'abc') -ceq 'BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD');
		& $report 'CRLF and LF text, with or without a byte-order mark, hash the same' (
			((Get-TextHash -Text "a`r`nb`r`n") -ceq (Get-TextHash -Text "a`nb`n")) -and ((Get-TextHash -Text "$([char]0xFEFF)a`nb`n") -ceq (Get-TextHash -Text "a`nb`n")) -and ((Get-TextHash -Text "a`nb") -cne (Get-TextHash -Text "a`nb`n")));

		& $report 'no switch refuses an unfrozen manifest' ((& $update) -eq 1 -and -not (Test-Path -LiteralPath $manifest));
		& $report '-Check with -Freeze writes nothing and reports the pending freeze' ((& $update -FreezeNow $true -CheckOnly $true) -eq 1 -and -not (Test-Path -LiteralPath $manifest));

		$code = & $update -FreezeNow $true;
		$written = [System.IO.File]::ReadAllText($manifest, $utf8);
		$expected = "{`r`n`t`"frozen`": true,`r`n`t`"scripts`": {`r`n`t`t`"core/00001-baseline.pgsql`": `"$(Get-TextHash -Text $core)`",`r`n`t`t`"logging/00001-baseline.pgsql`": `"$(Get-TextHash -Text $logging)`"`r`n`t}`r`n}`r`n";
		& $report '-Freeze lists every script, sets the flag and writes CRLF, tabs and a final newline' ($code -eq 0 -and $written -ceq $expected);

		$bytes = [System.IO.File]::ReadAllBytes($manifest);
		& $report 'a second -Freeze changes nothing' ((& $update -FreezeNow $true) -eq 0 -and [System.Linq.Enumerable]::SequenceEqual($bytes, [System.IO.File]::ReadAllBytes($manifest)));
		& $report 'no switch on a frozen, current manifest changes nothing and -Check passes' ((& $update) -eq 0 -and (& $update -CheckOnly $true) -eq 0 -and [System.Linq.Enumerable]::SequenceEqual($bytes, [System.IO.File]::ReadAllBytes($manifest)));

		[System.IO.File]::WriteAllBytes((Join-Path $root 'core/00002-add-index.pgsql'), $utf8.GetBytes("-- two`r`n"));
		& $report '-Check names a new script and writes nothing' ((& $update -CheckOnly $true) -eq 1 -and [System.Linq.Enumerable]::SequenceEqual($bytes, [System.IO.File]::ReadAllBytes($manifest)));
		$code = & $update;
		$read = Read-Manifest -Path $manifest;
		& $report 'a plain run adds the new script and keeps the other hashes' ($code -eq 0 -and $read.Frozen -and $read.Scripts.Count -eq 3 -and $read.Scripts['core/00001-baseline.pgsql'] -ceq (Get-TextHash -Text $core) -and $read.Scripts['core/00002-add-index.pgsql'] -ceq (Get-TextHash -Text "-- two`n"));

		$bytes = [System.IO.File]::ReadAllBytes($manifest);
		[System.IO.File]::WriteAllBytes((Join-Path $root 'core/00001-baseline.pgsql'), $utf8.GetBytes($core.Replace('core', 'Core')));
		& $report 'a changed script fails and writes nothing' ((& $update) -eq 1 -and [System.Linq.Enumerable]::SequenceEqual($bytes, [System.IO.File]::ReadAllBytes($manifest)));
		& $report 'a changed script fails -Freeze as well' ((& $update -FreezeNow $true) -eq 1);

		[System.IO.File]::WriteAllBytes((Join-Path $root 'core/00001-baseline.pgsql'), $utf8.GetBytes($core.Replace("`r`n", "`n")));
		& $report 'a script with LF line ends instead of CRLF is still the published one' ((& $update) -eq 0);

		Remove-Item -LiteralPath (Join-Path $root 'logging/00001-baseline.pgsql');
		& $report 'a removed script fails and writes nothing' ((& $update) -eq 1 -and [System.Linq.Enumerable]::SequenceEqual($bytes, [System.IO.File]::ReadAllBytes($manifest)));
		[System.IO.File]::WriteAllBytes((Join-Path $root 'logging/00001-baseline.pgsql'), $utf8.GetBytes($logging));

		$full = Join-Path $root 'core/full/00002-baseline.pgsql';
		New-Item -ItemType Directory -Force -Path (Split-Path -Parent $full) | Out-Null;
		[System.IO.File]::WriteAllBytes($full, $utf8.GetBytes("-- full`r`n"));
		$code = & $update;
		$read = Read-Manifest -Path $manifest;
		& $report 'a plain run adds a full-install script' ($code -eq 0 -and $read.Scripts.ContainsKey('core/full/00002-baseline.pgsql') -and $read.Scripts['core/full/00002-baseline.pgsql'] -ceq (Get-TextHash -Text "-- full`n"));

		[System.IO.File]::WriteAllBytes($full, $utf8.GetBytes("-- edited`r`n"));
		& $report 'a changed full-install script fails' ((& $update) -eq 1);
	}
	finally {
		Remove-Item -LiteralPath $root -Recurse -Force;
	}

	# Against the manifest of a base branch: an edit that also rewrites or drops its entry passes the check of the tree alone.
	$root = New-ScriptTree -Scripts @{ 'core/00001-baseline.pgsql' = $core; 'logging/00001-baseline.pgsql' = $logging };
	$manifest = Join-Path $root 'frozen-scripts.json';
	$base = Join-Path $root 'base.json';
	$compare = {
		param([string]$Baseline)
		Invoke-Update -Manifest $manifest -Root $root -FreezeNow $false -CheckOnly $true -Baseline $Baseline 6>$null;
	};
	$rewrite = {
		Remove-Item -LiteralPath $manifest -ErrorAction SilentlyContinue;
		Invoke-Update -Manifest $manifest -Root $root -FreezeNow $true -CheckOnly $false 6>$null | Out-Null;
	};

	try {
		& $rewrite;
		Copy-Item -LiteralPath $manifest -Destination $base;
		& $report 'a manifest equal to the baseline passes' ((& $compare -Baseline $base) -eq 0);

		[System.IO.File]::WriteAllBytes((Join-Path $root 'core/00002-add-index.pgsql'), $utf8.GetBytes("-- two`r`n"));
		& $rewrite;
		& $report 'a script listed after the baseline passes' ((& $compare -Baseline $base) -eq 0);

		[System.IO.File]::WriteAllBytes((Join-Path $root 'core/00001-baseline.pgsql'), $utf8.GetBytes($core.Replace('core', 'Core')));
		& $rewrite;
		& $report 'an edited script with a rewritten hash passes without a baseline' ((& $compare -Baseline '') -eq 0);
		& $report 'an edited script with a rewritten hash fails against the baseline' ((& $compare -Baseline $base) -eq 1);

		[System.IO.File]::WriteAllBytes((Join-Path $root 'core/00001-baseline.pgsql'), $utf8.GetBytes($core));
		Remove-Item -LiteralPath (Join-Path $root 'logging/00001-baseline.pgsql');
		& $rewrite;
		& $report 'a removed script with a dropped entry fails against the baseline' ((& $compare -Baseline $base) -eq 1);

		$missing = $false;
		try {
			& $compare -Baseline (Join-Path $root 'absent.json') | Out-Null;
		}
		catch {
			$missing = $true;
		}

		& $report 'a baseline that does not exist is an error, not an empty baseline' $missing;
	}
	finally {
		Remove-Item -LiteralPath $root -Recurse -Force;
	}

	return $state.Failed;
}

if ($SelfTest) {
	$failures = Invoke-SelfTest;
	if ($failures -eq 0) {
		Write-Host 'The self-test passed.';
		exit 0;
	}

	Write-Host "$failures case(s) of the self-test failed.";
	exit 1;
}

$repositoryRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot);
if (-not $ScriptRoot) {
	$ScriptRoot = Join-Path $repositoryRoot 'database/postgresql';
}

if (-not $ManifestPath) {
	$ManifestPath = Join-Path $ScriptRoot 'frozen-scripts.json';
}

exit (Invoke-Update -Manifest $ManifestPath -Root $ScriptRoot -FreezeNow $Freeze.IsPresent -CheckOnly $Check.IsPresent -Baseline $BaselinePath);
