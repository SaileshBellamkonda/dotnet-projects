# ----------------------------------------------------------------------------------
# Copyright (c) 2026 Sailesh Bellamkonda.
# Licensed under the MIT License. See LICENSE file in the project root for full license information.
# ----------------------------------------------------------------------------------

<#
.SYNOPSIS
	Converts the ntc-templates collection (templates, index, license) of a given tag into the TextExtract bundles of NetTiller
	(the template folder of every vendor that has moved, and the shared bundle of the NetTiller.Templates.TextExtract project for a
	vendor that has not) and refreshes the curated conformance fixtures from the same tag.

.DESCRIPTION
	Stages ntc_templates/templates/*.textfsm and ntc_templates/templates/index from the networktocode/ntc-templates
	repository at the given tag, together with the upstream LICENSE, in a staging directory and records the tag in
	NTC_TEMPLATES_VERSION there. The staged copy is only the input of the converter and is not kept in the repository:
	the repository holds the converted bundles (src/nettiller/Drivers/<Vendor>/templates), which each vendor project embeds
	as resources, so re-running this script and rebuilding is how the bundled templates are upgraded.

	Files are staged byte for byte: the collection is third-party data, so no line-ending or whitespace
	normalization is applied.

	Without -SourcePath the tag is fetched with a shallow "git clone" into a temporary directory that is removed
	afterwards. The clone is made with core.autocrlf=false and core.eol=lf (set before the checkout), so a Windows git
	configuration cannot turn the templates into CRLF files and the vendored bytes are the upstream bytes. With -SourcePath an existing
	local clone is used instead (no network); when it is a git clone its checked-out tag must equal -Tag, and the script
	warns when that clone has local changes or a line-ending conversion configured, because its working tree then may
	not hold the upstream bytes (clone it again with "git -c core.autocrlf=false -c core.eol=lf clone").

	The script refuses to vendor content whose LICENSE is not the Apache License, because the notice shipped with
	the package (THIRD-PARTY-NOTICES.md) states that license. Existing *.textfsm files, index, LICENSE and
	NTC_TEMPLATES_VERSION in a staging directory that was passed in are removed first, so templates dropped upstream
	disappear here too.

	The curated conformance fixtures (test/nettiller/Templates/TextExtract/Fixtures/tests: the raw device output and reference YAML
	of a subset of the ntc-templates test suite) are refreshed from the same clone: every file already in that directory
	is replaced, byte for byte, by the file with the same relative path under the clone's tests/ directory, and
	Fixtures/LICENSE by the upstream LICENSE (the fixtures carry a .gitattributes with "* -text", so git keeps the bytes
	as they are). The curated set itself is not changed: fixtures that upstream adds are not picked up. A fixture that
	does not exist at the tag any more stops the script before anything is written; -DropMissingFixtures removes it (both
	files of the raw/yml pair) instead, and -SkipFixtures leaves the fixtures alone. After a tag bump run the full
	conformance set (NTC_TEMPLATES_TESTS_DIR=<clone>/tests, see docs/guide/nettiller/04b-parsing-templates.md): every fixture has to pass.

	After the staging the script runs the converter application (src/apps/Cli/TextExtract) over the staged directory and
	writes the bundles of the TextExtract engine, the converted templates, the catalog, the licence and the version file
	(docs/dev/textextract/converter-spec.md section 4): for every vendor that has moved, the folder src/nettiller/Drivers/<Vendor>/templates,
	and the shared bundle in src/nettiller/Templates/TextExtract/templates for a vendor that has not. The converter is all-or-nothing, and so is the script:
	every converter run writes into a temporary root, every exit code is checked, and only when every run has succeeded are
	the converted files copied into their destinations. A template that cannot be converted stops the script with the
	converter's report and leaves every destination as it was, so no vendor can end up on another NTC_TEMPLATES_VERSION than
	the others. Pass -SkipConversion to refresh the fixtures only. The script then prints the command that runs the conformance
	gates of the engine over the new bundles. The curated fixtures are written after the bundles, so a failed conversion leaves
	them as they were too.

	The copy into the destinations is guarded as a whole: once the first destination was started, anything that stops the run
	before the bundles and the fixtures step are both done (an error, a stop, Ctrl-C) puts every started destination back from the
	copies that were made first, and a folder that the copy created is removed again. The fixtures are not rolled back: their bytes
	are the upstream bytes of the tag, so running the same command again converges, and
	git checkout -- test/nettiller/Templates/TextExtract/Fixtures restores them too. When the rollback itself cannot finish, the
	temporary folder that holds the saved copies is kept and its path is printed. A hard kill (SIGKILL, power loss) cannot be rolled
	back; run the same command again, which converges, or restore the bundle folders from git, since they are tracked
	(git checkout -- <bundle folders>).

	Each bundle is trimmed to the platforms that NetTiller has a driver for: the converter reads and converts the whole
	collection, but writes only the catalog entries of the platforms in a platform file and the templates those entries name.
	The platform file of the shared bundle (-PlatformsPath, by default src/nettiller/Templates/TextExtract/bundle-platforms.txt)
	lists the template platforms of the default driver registry that no vendor package serves, each marked as without templates
	(every vendor has moved, so the shared bundle holds no template); a test keeps it equal to that registry. The script stops
	before anything is written, while a vendor row has not moved, when the file is missing.

	The platforms are grouped per vendor in the vendor table at the top of the script: one row per vendor with its name, its
	platforms (a name followed by no-templates is a platform without templates of its own, as in the platform file) and a Moved
	flag. The vendors that have not moved share the shared bundle: one converter run with the whole platform file. A vendor that
	has moved gets a converter run of its own with a platform file that the script writes from its row (named
	bundle-platforms.txt, because the catalog names the platform file it was trimmed with) and writes
	<DriversPath>/<Vendor>/templates; the shared run is left out when every vendor has moved. Only the converter's own files
	(*.textextract, the catalog, LICENSE and NTC_TEMPLATES_VERSION) are replaced in a destination; other files in the folder, such
	as a .gitattributes, stay. To move a vendor, set Moved to $true in its row and delete its platforms from the platform file of
	the shared bundle; the script refuses a moved vendor whose platform is still listed there, because two destinations would then
	hold the same templates. -MovedVendors tries a move without editing the table.

.PARAMETER Tag
	The ntc-templates git tag to convert, for example v9.3.0.

.PARAMETER SourcePath
	Optional path to a local clone of ntc-templates. When omitted the tag is cloned from GitHub.

.PARAMETER DestinationPath
	Optional staging directory for the copy of the collection that the converter reads. Defaults to a new temporary directory
	that is removed when the script ends; a directory that is passed in is kept.

.PARAMETER FixturesPath
	Optional directory of the curated fixtures (it holds tests/ and LICENSE). Defaults to
	test/nettiller/Templates/TextExtract/Fixtures under the repository root. A directory without tests/ is skipped with a warning.

.PARAMETER SkipFixtures
	Converts the templates only and leaves the curated fixtures as they are.

.PARAMETER DropMissingFixtures
	Removes the curated fixtures that do not exist at the tag instead of stopping the script.

.PARAMETER BundlePath
	Optional output directory of the converted shared bundle (the one the vendors that have not moved share). Defaults to
	src/nettiller/Templates/TextExtract/templates under the repository root; the folder does not exist while every vendor row of
	the table has moved, and the script writes it only when a row has not.

.PARAMETER PlatformsPath
	Optional path of the platform file that is passed to the converter as --platforms for the shared bundle: the platforms whose
	catalog entries and templates the shared bundle keeps (docs/dev/textextract/converter-spec.md section 4). Defaults to
	src/nettiller/Templates/TextExtract/bundle-platforms.txt under the repository root, the file that sits next to the bundle
	folder. Ignored with -SkipConversion, and not read when every vendor has moved.

.PARAMETER DriversPath
	Optional root of the template folders of the vendors that have moved: a moved vendor is written to
	<DriversPath>/<Vendor>/templates. Defaults to src/nettiller/Drivers under the repository root.

.PARAMETER MovedVendors
	Optional names of vendors of the vendor table that are treated as moved for this run, in addition to the rows that are
	marked moved, as a comma-separated list or several values (the name of a row, for example Arista). Use it with
	-PlatformsPath, -DriversPath and -BundlePath on scratch copies to try a move before the table is changed. The names are
	case-sensitive (the names of the table are the canonical ones) and every value is trimmed. A name that is not in the table
	stops the script with the list of the valid names, and so does an empty value or an empty element such as a trailing comma.

.PARAMETER ConverterPath
	Test hook: optional path of an executable that is run instead of "dotnet run --project
	src/apps/Cli/TextExtract/Apps.Cli.TextExtract.csproj -c Release --". Nothing in the repository or in CI passes it. It gets the
	same arguments after that point: convert <staged collection> <output directory> --platforms <file>, and its exit code is
	checked the same way.

.PARAMETER SkipConversion
	Refreshes the fixtures only: nothing is staged and the converter is not run.

.EXAMPLE
	.\Sync-NtcTemplates.ps1 -Tag v9.3.0
	Clones tag v9.3.0 from GitHub, converts it and refreshes the fixtures.

.EXAMPLE
	.\Sync-NtcTemplates.ps1 -Tag v9.3.0 -SourcePath ~/src/ntc-templates
	Converts tag v9.3.0 from an existing local clone.

.EXAMPLE
	.\Sync-NtcTemplates.ps1 -Tag v9.4.0 -DestinationPath /tmp/try/staging -FixturesPath /tmp/try/Fixtures -BundlePath /tmp/try/bundle
	Dry run: writes to copies of the directories, so the result can be compared with the working tree before it is applied
	for real.

.EXAMPLE
	.\Sync-NtcTemplates.ps1 -Tag v9.3.0 -SourcePath ~/src/ntc-templates -MovedVendors Cisco `
		-PlatformsPath /tmp/try/shared-platforms/bundle-platforms.txt -BundlePath /tmp/try/bundle `
		-DriversPath /tmp/try/Drivers -FixturesPath /tmp/try/Fixtures
	Tries the move of one vendor in scratch directories: the shared bundle is converted with the platform file that no longer
	lists the vendor, and the vendor is converted into /tmp/try/Drivers/Cisco/templates.
#>

[CmdletBinding()]
param(
	[Parameter(Mandatory = $true)]
	[ValidatePattern('^[A-Za-z0-9][A-Za-z0-9._-]*$')]
	[string]$Tag,

	[Parameter(Mandatory = $false)]
	[string]$SourcePath,

	[Parameter(Mandatory = $false)]
	[string]$DestinationPath,

	[Parameter(Mandatory = $false)]
	[string]$FixturesPath,

	[Parameter(Mandatory = $false)]
	[switch]$SkipFixtures,

	[Parameter(Mandatory = $false)]
	[switch]$DropMissingFixtures,

	[Parameter(Mandatory = $false)]
	[string]$BundlePath,

	[Parameter(Mandatory = $false)]
	[string]$PlatformsPath,

	[Parameter(Mandatory = $false)]
	[string]$DriversPath,

	[Parameter(Mandatory = $false)]
	[string[]]$MovedVendors,

	[Parameter(Mandatory = $false)]
	[string]$ConverterPath,

	[Parameter(Mandatory = $false)]
	[switch]$SkipConversion
)

$ErrorActionPreference = 'Stop';
Set-StrictMode -Version Latest;

# The vendor table: one row per vendor that owns template platforms. Platforms holds the lines of the platform file that belong to
# the vendor (a name followed by no-templates is a platform that has no template of its own and falls back to another platform of
# the same vendor). Moved says whether the templates of the vendor already sit in its own folder (<DriversPath>/<Name>/templates)
# instead of the shared bundle. Moving a vendor: set its Moved to $true and delete its platforms from the platform file of the
# shared bundle.
# The rows hold the template platforms of the nine vendors and the fallback platforms of those vendors' own drivers (cisco_ioswlc and
# cisco_xe fall back to cisco_ios, huawei_vrpv8 to huawei_vrp): the platform file that is generated for a moved vendor has to carry the
# platforms of its own drivers. The six other platforms without templates (endpoint_only, frr, generic, generic_termserver, nokia_srl,
# terminal_server) belong to no vendor and are in no row; they stay in the platform file of the shared bundle.
$vendors = @(
	[pscustomobject]@{ Name = 'Arista'; Platforms = @('arista_eos'); Moved = $true },
	[pscustomobject]@{
		Name = 'Cisco'; Moved = $true
		Platforms = @('cisco_asa', 'cisco_ios', 'cisco_ioswlc no-templates', 'cisco_nxos', 'cisco_xe no-templates', 'cisco_xr')
	},
	[pscustomobject]@{ Name = 'Fortinet'; Platforms = @('fortinet'); Moved = $true },
	[pscustomobject]@{ Name = 'Huawei'; Platforms = @('huawei_vrp', 'huawei_vrpv8 no-templates'); Moved = $true },
	[pscustomobject]@{ Name = 'Juniper'; Platforms = @('juniper_junos'); Moved = $true },
	[pscustomobject]@{ Name = 'Linux'; Platforms = @('linux'); Moved = $true },
	[pscustomobject]@{ Name = 'MikroTik'; Platforms = @('mikrotik_routeros'); Moved = $true },
	[pscustomobject]@{ Name = 'PaloAlto'; Platforms = @('paloalto_panos'); Moved = $true },
	[pscustomobject]@{ Name = 'Vyos'; Platforms = @('brocade_vyos', 'vyatta_vyos', 'vyos'); Moved = $true }
);

# The path of a fixture file without its extension: the raw and yml files of one fixture share it.
function Get-FixtureKey([string]$RelativePath) {
	return $RelativePath.Substring(0, $RelativePath.Length - [System.IO.Path]::GetExtension($RelativePath).Length);
}

# The name of the catalog file that the converter writes into every bundle (the catalog file name of the converter's own writer).
$catalogFileName = 'index.textextract-catalog';

# The platforms of a platform file or of a vendor row, in order: a line is a platform name, optionally followed by exactly no-templates
# (the converter's rule: case-sensitive, nothing else after it; any other second word, or a third word, leaves the platform
# template-bearing here, while the converter refuses such a file); a hash sign starts a comment that runs to the end of the line, and a
# blank line is ignored.
function Get-PlatformEntries([string[]]$Lines) {
	$entries = @();
	foreach ($line in $Lines) {
		$words = @((($line -split '#', 2)[0]) -split '\s+' | Where-Object { $_ });
		if ($words.Count -gt 0) {
			$entries += [pscustomobject]@{ Name = $words[0]; NoTemplates = ($words.Count -eq 2 -and $words[1] -ceq 'no-templates') };
		}
	}

	return , $entries;
}

# The platform names of a platform file or of a vendor row.
function Get-PlatformNames([string[]]$Lines) {
	$names = @();
	foreach ($entry in (Get-PlatformEntries $Lines)) {
		$names += $entry.Name;
	}

	return , $names;
}

# The files that the converter owns in a bundle folder (the rule of the converter's own writer): templates, catalog, licence and
# version file. Any other file in the folder, a .gitattributes for example, is not the converter's and is never touched.
function Get-BundleFiles([string]$Directory) {
	if (-not (Test-Path -LiteralPath $Directory -PathType Container)) {
		return , @();
	}

	return , @(Get-ChildItem -LiteralPath $Directory -File -Force | Where-Object {
		$_.Name.EndsWith('.textextract', [System.StringComparison]::Ordinal) -or $_.Name -cin @($catalogFileName, 'LICENSE', 'NTC_TEMPLATES_VERSION')
	});
}

# Copies the files that are about to be replaced aside, and notes the topmost folder that writing a destination would create. Nothing
# in a destination is changed here.
function Save-Bundles($Runs, [string]$BackupRoot) {
	$index = 0;
	foreach ($run in $Runs) {
		$run.Backup = Join-Path $BackupRoot ([string]$index);
		New-Item -ItemType Directory -Force -Path $run.Backup | Out-Null;
		foreach ($file in (Get-BundleFiles $run.Destination)) {
			Copy-Item -LiteralPath $file.FullName -Destination (Join-Path $run.Backup $file.Name);
		}

		# The destinations are absolute paths (resolved once at the top of the script), so the folders are looked for where they really are.
		$probe = $run.Destination;
		while ($probe.Length -gt 0 -and -not (Test-Path -LiteralPath $probe)) {
			$run.CreatedRoot = $probe;
			$probe = Split-Path -Parent $probe;
		}

		$index++;
	}
}

# Replaces the converter's files in every destination by the converted ones. A destination counts as started before its first
# change, so that Restore-Bundles also puts back a destination that this function left half written.
function Write-Bundles($Runs) {
	foreach ($run in $Runs) {
		$run.Started = $true;
		New-Item -ItemType Directory -Force -Path $run.Destination | Out-Null;
		foreach ($file in (Get-BundleFiles $run.Destination)) {
			Remove-Item -LiteralPath $file.FullName -Force;
		}

		foreach ($file in (Get-BundleFiles $run.Output)) {
			Copy-Item -LiteralPath $file.FullName -Destination (Join-Path $run.Destination $file.Name) -Force;
		}
	}
}

# Puts every started destination back from the copies of Save-Bundles (a folder that the writing created is removed). It never throws:
# a destination that cannot be put back is reported with a warning and makes the result $false. A destination counts as put back only
# when that has been checked afterwards: a created folder is gone, and every converter file of a folder that existed is the saved copy
# and no other converter file is left.
function Restore-Bundles($Runs) {
	$restored = $true;
	foreach ($run in $Runs) {
		if (-not $run.Started) {
			continue;
		}

		try {
			if ($null -ne $run.CreatedRoot) {
				# Several destinations can share a folder that did not exist; the first one to be put back removes it for all.
				if (Test-Path -LiteralPath $run.CreatedRoot) {
					Remove-Item -LiteralPath $run.CreatedRoot -Recurse -Force;
				}

				if (Test-Path -LiteralPath $run.Destination) {
					throw "the folder $($run.Destination), which this run created, is still there";
				}

				continue;
			}

			# foreach, not a pipeline: it is safe for a folder that held no converter file and for one that held a single file.
			$kept = @(foreach ($file in (Get-BundleFiles $run.Backup)) { $file.Name });
			foreach ($file in (Get-BundleFiles $run.Destination)) {
				if ($file.Name -cnotin $kept) {
					Remove-Item -LiteralPath $file.FullName -Force;
				}
			}

			foreach ($file in (Get-BundleFiles $run.Backup)) {
				Copy-Item -LiteralPath $file.FullName -Destination (Join-Path $run.Destination $file.Name) -Force;
			}

			$now = @(foreach ($file in (Get-BundleFiles $run.Destination)) { $file.Name });
			if ($now.Count -ne $kept.Count) {
				throw "$($now.Count) converter file(s) are in $($run.Destination), the saved copy holds $($kept.Count)";
			}

			foreach ($file in (Get-BundleFiles $run.Backup)) {
				$target = Join-Path $run.Destination $file.Name;
				if (-not (Test-Path -LiteralPath $target -PathType Leaf)) {
					throw "$target is missing";
				}

				if ((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -ne (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash) {
					throw "$target is not the saved copy";
				}
			}
		}
		catch {
			$restored = $false;
			Write-Warning "Could not put $($run.Destination) back as it was: $($_.Exception.Message)";
		}
	}

	return $restored;
}

$repositoryUrl = 'https://github.com/networktocode/ntc-templates.git';
$repoRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path;
$stagingIsTemporary = $false;
if ([string]::IsNullOrWhiteSpace($DestinationPath)) {
	$DestinationPath = Join-Path ([System.IO.Path]::GetTempPath()) ("ntc-staging-" + [guid]::NewGuid().ToString('N'));
	$stagingIsTemporary = $true;
}

if ([string]::IsNullOrWhiteSpace($FixturesPath)) {
	$FixturesPath = Join-Path $repoRoot 'test/nettiller/Templates/TextExtract/Fixtures';
}

if ([string]::IsNullOrWhiteSpace($BundlePath)) {
	$BundlePath = Join-Path $repoRoot 'src/nettiller/Templates/TextExtract/templates';
}

if ([string]::IsNullOrWhiteSpace($PlatformsPath)) {
	$PlatformsPath = Join-Path $repoRoot 'src/nettiller/Templates/TextExtract/bundle-platforms.txt';
}

if ([string]::IsNullOrWhiteSpace($DriversPath)) {
	$DriversPath = Join-Path $repoRoot 'src/nettiller/Drivers';
}

# A relative path follows PowerShell's location (Set-Location), but .NET calls and the converter resolve it against the process working
# directory, which Set-Location does not change: make every path absolute here, once, and use these from now on.
$DestinationPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($DestinationPath);
$FixturesPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($FixturesPath);
$BundlePath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($BundlePath);
$PlatformsPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($PlatformsPath);
$DriversPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($DriversPath);

# -MovedVendors marks rows of the table as moved for this run; pwsh -File passes a comma-separated list as one value. Every element is
# trimmed and has to be a name of the table (case-sensitive): an empty one, such as a trailing comma, is an error too.
$vendorNames = (@($vendors | ForEach-Object { $_.Name })) -join ', ';
if ($null -ne $MovedVendors) {
	foreach ($value in $MovedVendors) {
		foreach ($element in ("$value" -split ',')) {
			$name = $element.Trim();
			if ($name.Length -eq 0) {
				throw "-MovedVendors holds an empty vendor name (in '$value'); the vendors are: $vendorNames.";
			}

			$row = @($vendors | Where-Object { $_.Name -ceq $name });
			if ($row.Count -eq 0) {
				throw "Unknown vendor '$name' in -MovedVendors; the vendors are: $vendorNames.";
			}

			$row[0].Moved = $true;
		}
	}
}

# The vendors that have not moved share one converter run into the shared bundle; every moved vendor has a run of its own.
$sharedVendors = @($vendors | Where-Object { -not $_.Moved });
$movedVendorRows = @($vendors | Where-Object { $_.Moved });
$convertShared = $sharedVendors.Count -gt 0;

if (-not $SkipConversion -and $convertShared) {
	if (-not (Test-Path -LiteralPath $PlatformsPath -PathType Leaf)) {
		throw "The platform file was not found at $PlatformsPath; pass -PlatformsPath, or -SkipConversion to refresh the fixtures only.";
	}

	$sharedPlatforms = Get-PlatformNames (Get-Content -LiteralPath $PlatformsPath);
	foreach ($vendor in $movedVendorRows) {
		foreach ($platform in (Get-PlatformNames $vendor.Platforms)) {
			if ($sharedPlatforms -ccontains $platform) {
				throw "The platform '$platform' of the moved vendor $($vendor.Name) is still listed in $PlatformsPath, so the shared bundle and the vendor folder would both hold its templates; delete it from the platform file.";
			}
		}
	}

	foreach ($vendor in $sharedVendors) {
		foreach ($platform in (Get-PlatformNames $vendor.Platforms)) {
			if (-not ($sharedPlatforms -ccontains $platform)) {
				Write-Warning "The platform '$platform' of $($vendor.Name) is not listed in $PlatformsPath, so the shared bundle will not keep its templates.";
			}
		}
	}
}

# When every vendor has moved the shared run is left out, so a platform that the platform file still lists with templates and that no
# row owns would be dropped without a word: stop before anything is written. Platforms marked no-templates have nothing to drop.
if (-not $SkipConversion -and -not $convertShared -and (Test-Path -LiteralPath $PlatformsPath -PathType Leaf)) {
	$ownedPlatforms = @();
	foreach ($vendor in $vendors) {
		$ownedPlatforms += Get-PlatformNames $vendor.Platforms;
	}

	$unowned = @();
	foreach ($entry in (Get-PlatformEntries (Get-Content -LiteralPath $PlatformsPath))) {
		if (-not $entry.NoTemplates -and -not ($ownedPlatforms -ccontains $entry.Name)) {
			$unowned += $entry.Name;
		}
	}

	if ($unowned.Count -gt 0) {
		throw ("Every vendor has moved, so the shared bundle is no longer converted, but $PlatformsPath still lists the platform(s) " +
			"$($unowned -join ', ') with templates that no vendor of the table owns; add a vendor row for them or delete them from the platform file.");
	}
}

if (-not $SkipConversion -and -not [string]::IsNullOrWhiteSpace($ConverterPath)) {
	if (-not (Test-Path -LiteralPath $ConverterPath -PathType Leaf)) {
		throw "The converter was not found at $ConverterPath; pass -ConverterPath of an executable, or leave it out to run the converter project.";
	}

	$ConverterPath = (Resolve-Path -LiteralPath $ConverterPath).Path;
}

# The converted bundles of every run are staged here until all of them are written, together with the copies of the files that the
# write replaces; the folder is removed when the script ends, unless putting a destination back failed.
$outputRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("ntc-output-" + [guid]::NewGuid().ToString('N'));

# $swapStarted: the destinations are being written, so a run that stops has to put them back. $committed: the bundles and the fixtures
# step are both done, which is the point from which nothing is put back any more.
$swapStarted = $false;
$committed = $false;
$keepOutputRoot = $false;
$droppedFixtureNames = @();

$temporaryClone = $null;
try {
	if ([string]::IsNullOrWhiteSpace($SourcePath)) {
		if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
			throw 'git is required to fetch ntc-templates; install git or pass -SourcePath with a local clone.';
		}

		$temporaryClone = Join-Path ([System.IO.Path]::GetTempPath()) ("ntc-templates-" + [guid]::NewGuid().ToString('N'));
		Write-Host "Cloning $repositoryUrl at $Tag ...";
		# core.autocrlf / core.eol from the user's git configuration must not rewrite the vendored bytes: they are set for the
		# checkout itself (--config applies before any file is written) and stay in the clone's own configuration.
		& git clone --quiet --depth 1 --branch $Tag --config core.autocrlf=false --config core.eol=lf $repositoryUrl $temporaryClone;
		if ($LASTEXITCODE -ne 0) {
			throw "git clone of tag '$Tag' failed (exit code $LASTEXITCODE).";
		}

		$SourcePath = $temporaryClone;
	}
	elseif (-not (Test-Path -LiteralPath $SourcePath -PathType Container)) {
		throw "Source path not found: $SourcePath";
	}

	$SourcePath = (Resolve-Path -LiteralPath $SourcePath).Path;
	$sourceTemplates = Join-Path $SourcePath 'ntc_templates/templates';
	$sourceIndex = Join-Path $sourceTemplates 'index';
	$sourceLicense = Join-Path $SourcePath 'LICENSE';
	foreach ($required in @($sourceTemplates, $sourceIndex, $sourceLicense)) {
		if (-not (Test-Path -LiteralPath $required)) {
			throw "Not an ntc-templates checkout (missing $required).";
		}
	}

	# A local clone must be at the requested tag, otherwise NTC_TEMPLATES_VERSION would lie.
	if ((Test-Path -LiteralPath (Join-Path $SourcePath '.git')) -and (Get-Command git -ErrorAction SilentlyContinue)) {
		$checkedOut = (& git -C $SourcePath describe --tags --exact-match HEAD 2>$null);
		if ($LASTEXITCODE -ne 0 -or $checkedOut -ne $Tag) {
			throw "The clone at $SourcePath is not checked out at tag '$Tag' (found: '$checkedOut'). Run: git -C $SourcePath checkout $Tag";
		}

		# Vendoring is byte for byte, so a modified or line-ending-converted working tree would not be the upstream content.
		$dirty = (& git -C $SourcePath status --porcelain 2>$null);
		if ($LASTEXITCODE -ne 0 -or -not [string]::IsNullOrWhiteSpace(($dirty | Out-String))) {
			Write-Warning "The clone at $SourcePath has local changes (or its status could not be read); the vendored files may differ from tag '$Tag'.";
		}

		$autocrlf = (& git -C $SourcePath config --get core.autocrlf 2>$null);
		$eol = (& git -C $SourcePath config --get core.eol 2>$null);
		if ($autocrlf -eq 'true' -or $eol -eq 'crlf') {
			Write-Warning "The clone at $SourcePath converts line endings (core.autocrlf='$autocrlf', core.eol='$eol'); its files may be CRLF. Clone again with: git -c core.autocrlf=false -c core.eol=lf clone";
		}
	}
	else {
		Write-Warning "Cannot verify that $SourcePath is at tag '$Tag' (no git metadata); recording '$Tag' as given.";
	}

	# Gate: the shipped notice states Apache-2.0, so refuse anything else.
	$licenseText = Get-Content -LiteralPath $sourceLicense -Raw;
	if ($licenseText -notmatch 'Apache License' -or $licenseText -notmatch 'Version 2\.0') {
		throw "The LICENSE at tag '$Tag' is not the Apache License 2.0; review it and update THIRD-PARTY-NOTICES.md before vendoring.";
	}

	$templates = @(Get-ChildItem -LiteralPath $sourceTemplates -Filter '*.textfsm' -File);
	if ($templates.Count -eq 0) {
		throw "No *.textfsm files found in $sourceTemplates.";
	}

	# Work out the fixture refresh before anything is written, so that a curated fixture that is gone at the tag stops the script
	# while the working tree is still untouched. A fixture is the raw/yml pair that shares a path without its extension.
	$fixtureCopies = @();
	$fixtureDrops = @();
	$curatedRoot = Join-Path $FixturesPath 'tests';
	$refreshFixtures = -not $SkipFixtures;
	if ($refreshFixtures -and -not (Test-Path -LiteralPath $curatedRoot -PathType Container)) {
		Write-Warning "No curated fixtures at $curatedRoot; the fixtures are not refreshed.";
		$refreshFixtures = $false;
	}

	if ($refreshFixtures) {
		$sourceTests = Join-Path $SourcePath 'tests';
		if (-not (Test-Path -LiteralPath $sourceTests -PathType Container)) {
			throw "Not an ntc-templates checkout (missing $sourceTests); pass -SkipFixtures to convert the templates only.";
		}

		$curatedRoot = (Resolve-Path -LiteralPath $curatedRoot).Path;
		$missing = @{};
		foreach ($file in @(Get-ChildItem -LiteralPath $curatedRoot -File -Recurse)) {
			$relative = [System.IO.Path]::GetRelativePath($curatedRoot, $file.FullName);
			$upstream = Join-Path $sourceTests $relative;
			if (Test-Path -LiteralPath $upstream -PathType Leaf) {
				$fixtureCopies += [pscustomobject]@{ From = $upstream; To = $file.FullName; Relative = $relative };
			}
			else {
				$missing[(Get-FixtureKey $relative)] = $true;
			}
		}

		if ($missing.Count -gt 0) {
			$names = @($missing.Keys | Sort-Object);
			if (-not $DropMissingFixtures) {
				throw "$($names.Count) curated fixture(s) do not exist at tag '$Tag' (nothing was written): $($names -join ', '). Pass -DropMissingFixtures to remove them, or -SkipFixtures to leave the fixtures alone.";
			}

			$droppedFixtureNames = $names;
			$fixtureDrops = @(Get-ChildItem -LiteralPath $curatedRoot -File -Recurse | Where-Object {
				$missing.ContainsKey((Get-FixtureKey ([System.IO.Path]::GetRelativePath($curatedRoot, $_.FullName))))
			});
			$fixtureCopies = @($fixtureCopies | Where-Object { -not $missing.ContainsKey((Get-FixtureKey $_.Relative)) });
		}
	}

	if (-not $SkipConversion) {
		New-Item -ItemType Directory -Force -Path $DestinationPath | Out-Null;
		Get-ChildItem -LiteralPath $DestinationPath -File | Where-Object {
			$_.Extension -eq '.textfsm' -or $_.Name -in @('index', 'LICENSE', 'NTC_TEMPLATES_VERSION')
		} | Remove-Item -Force;

		foreach ($template in $templates) {
			Copy-Item -LiteralPath $template.FullName -Destination (Join-Path $DestinationPath $template.Name);
		}

		Copy-Item -LiteralPath $sourceIndex -Destination (Join-Path $DestinationPath 'index');
		Copy-Item -LiteralPath $sourceLicense -Destination (Join-Path $DestinationPath 'LICENSE');
		[System.IO.File]::WriteAllText((Join-Path $DestinationPath 'NTC_TEMPLATES_VERSION'), "$Tag`n", [System.Text.UTF8Encoding]::new($false));

		$bytes = (Get-ChildItem -LiteralPath $DestinationPath -File | Measure-Object -Property Length -Sum).Sum;
		Write-Host "Staged ntc-templates $Tag in $DestinationPath";
		Write-Host "  $($templates.Count) templates, index, LICENSE, NTC_TEMPLATES_VERSION ($bytes bytes)";
	}

	if (-not $SkipConversion) {
		$converterProject = Join-Path $repoRoot 'src/apps/Cli/TextExtract/Apps.Cli.TextExtract.csproj';
		if ([string]::IsNullOrWhiteSpace($ConverterPath) -and -not (Test-Path -LiteralPath $converterProject -PathType Leaf)) {
			throw "The converter project was not found at $converterProject; pass -SkipConversion to refresh the fixtures only.";
		}

		# One run per destination: the shared bundle with the platform file as it is, then every moved vendor with a platform file
		# written from its row. The file is named like the shared one because the catalog names the platform file it was trimmed with.
		$runs = @();
		if ($convertShared) {
			$runs += [pscustomobject]@{
				Label = 'the shared bundle'; Platforms = $PlatformsPath; Output = (Join-Path $outputRoot 'shared'); Destination = $BundlePath;
				Backup = $null; CreatedRoot = $null; Started = $false
			};
		}

		foreach ($vendor in $movedVendorRows) {
			$platformsFolder = Join-Path $outputRoot "platforms/$($vendor.Name)";
			New-Item -ItemType Directory -Force -Path $platformsFolder | Out-Null;
			$platformsFile = Join-Path $platformsFolder 'bundle-platforms.txt';
			[System.IO.File]::WriteAllText($platformsFile, (($vendor.Platforms -join "`n") + "`n"), [System.Text.UTF8Encoding]::new($false));
			$runs += [pscustomobject]@{
				Label = "the vendor $($vendor.Name)"; Platforms = $platformsFile; Output = (Join-Path $outputRoot "vendors/$($vendor.Name)");
				Destination = (Join-Path $DriversPath "$($vendor.Name)/templates"); Backup = $null; CreatedRoot = $null; Started = $false
			};
		}

		# Nothing is written to a destination until every run has succeeded.
		foreach ($run in $runs) {
			Write-Host "Converting the staged templates for $($run.Label), keeping the platforms of $($run.Platforms) ...";
			if ([string]::IsNullOrWhiteSpace($ConverterPath)) {
				& dotnet run --project $converterProject -c Release -- convert $DestinationPath $run.Output --platforms $run.Platforms | Out-Host;
			}
			else {
				& $ConverterPath convert $DestinationPath $run.Output --platforms $run.Platforms | Out-Host;
			}

			if ($LASTEXITCODE -ne 0) {
				throw "The converter failed for $($run.Label) (exit code $LASTEXITCODE); nothing was written and every bundle folder is unchanged. Fix the cause (the report above names the file) and run the script again.";
			}
		}

		# Every vendor has to end up on the tag of the staged collection, so an output that does not carry it is not written; an output
		# without its catalog is not a bundle (the converter exits 0 only after writing it), and it must not replace a destination.
		foreach ($run in $runs) {
			$versionFile = Join-Path $run.Output 'NTC_TEMPLATES_VERSION';
			if (-not (Test-Path -LiteralPath $versionFile -PathType Leaf) -or [System.IO.File]::ReadAllText($versionFile).Trim() -cne $Tag) {
				throw "The converter output for $($run.Label) does not carry NTC_TEMPLATES_VERSION $Tag; nothing was written and every bundle folder is unchanged.";
			}

			if (-not (Test-Path -LiteralPath (Join-Path $run.Output $catalogFileName) -PathType Leaf)) {
				throw "The converter output for $($run.Label) has no $catalogFileName; nothing was written and every bundle folder is unchanged.";
			}
		}

		# From here a run that stops, whatever the reason, puts the started destinations back (see the finally block).
		Save-Bundles $runs (Join-Path $outputRoot 'backup');
		$swapStarted = $true;
		Write-Bundles $runs;
		foreach ($run in $runs) {
			Write-Host "Bundle for $($run.Label) written to $($run.Destination) ($((Get-BundleFiles $run.Destination).Count) files)";
		}

		Write-Host 'Bundles written. Check them with the conformance gates of the engine:';
		Write-Host "  `$env:NTC_TEMPLATES_TESTS_DIR = '$(Join-Path $SourcePath 'tests')'; dotnet test --project test/foundation/TextExtract/TextExtract.Tests.csproj -c Release -- --filter-namespace GoldBull.TextExtract.Conformance";
	}

	# The fixtures are written last, so a conversion that fails leaves them as they were.
	if ($refreshFixtures) {
		$changed = 0;
		foreach ($copy in $fixtureCopies) {
			if ((Get-FileHash -LiteralPath $copy.From -Algorithm SHA256).Hash -ne (Get-FileHash -LiteralPath $copy.To -Algorithm SHA256).Hash) {
				$changed++;
			}

			Copy-Item -LiteralPath $copy.From -Destination $copy.To -Force;
		}

		if ($fixtureDrops.Count -gt 0) {
			Write-Warning "Removing $($droppedFixtureNames.Count) curated fixture(s) that do not exist at tag '$Tag': $($droppedFixtureNames -join ', ')";
		}

		foreach ($file in $fixtureDrops) {
			Remove-Item -LiteralPath $file.FullName -Force;
			# Drop the platform and command directories the last fixture of which was removed.
			$directory = $file.Directory;
			while ($directory.FullName -ne $curatedRoot -and @(Get-ChildItem -LiteralPath $directory.FullName -Force).Count -eq 0) {
				Remove-Item -LiteralPath $directory.FullName -Force;
				$directory = $directory.Parent;
			}
		}

		Copy-Item -LiteralPath $sourceLicense -Destination (Join-Path $FixturesPath 'LICENSE') -Force;
		Write-Host "Refreshed the curated fixtures in $curatedRoot";
		Write-Host "  $($fixtureCopies.Count) files copied ($changed changed), $($fixtureDrops.Count) dropped, LICENSE";
		Write-Host "  Run the full conformance set with NTC_TEMPLATES_TESTS_DIR=$(Join-Path $SourcePath 'tests'); every fixture has to pass";
	}

	# The run is complete only here: the bundles and the fixtures step are both done.
	$committed = $true;
}
finally {
	# An error, a stop or Ctrl-C after the first destination was started ends up here without $committed: put the destinations back.
	# The saved copies stay on disk when that does not work, so that nothing is lost.
	if ($swapStarted -and -not $committed) {
		if (Restore-Bundles $runs) {
			Write-Warning 'The run did not complete; every destination that was started was put back as it was.';
		}
		else {
			$keepOutputRoot = $true;
			Write-Warning ("The run did not complete and not every destination could be put back as it was. The saved copies of the replaced files are kept in " +
				"$outputRoot (folder backup, one numbered subfolder per destination); copy them back, restore the bundle folders with git checkout, or run the same command again.");
		}
	}

	if ($stagingIsTemporary -and (Test-Path -LiteralPath $DestinationPath)) {
		Remove-Item -LiteralPath $DestinationPath -Recurse -Force -ErrorAction SilentlyContinue;
	}

	if (-not $keepOutputRoot -and (Test-Path -LiteralPath $outputRoot)) {
		Remove-Item -LiteralPath $outputRoot -Recurse -Force -ErrorAction SilentlyContinue;
	}

	if ($null -ne $temporaryClone -and (Test-Path -LiteralPath $temporaryClone)) {
		Remove-Item -LiteralPath $temporaryClone -Recurse -Force -ErrorAction SilentlyContinue;
	}
}
