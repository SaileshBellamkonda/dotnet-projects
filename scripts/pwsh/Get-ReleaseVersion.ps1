# ----------------------------------------------------------------------------------
# Copyright (c) 2026 Sailesh Bellamkonda.
# Licensed under the MIT License. See LICENSE file in the project root for full license information.
# ----------------------------------------------------------------------------------

<#
.SYNOPSIS
	Release version: reads the package version from a GitHub release and fails when the release does not fit it.

.DESCRIPTION
	The CI workflow runs this for a published GitHub release, before anything is built. The version is the tag of the release: major.minor.patch with an optional
	pre-release suffix and an optional leading 'v' ('3.0.0', 'v3.0.0-alpha.1'). The parts are written as the outputs major, minor, patch, suffix and version, which the
	build and pack jobs hand to MSBuild as MajorVersion, MinorVersion, PatchVersion and VersionSuffix.

	WHAT FAILS
	- The tag is not such a version (build metadata after '+' is not accepted either: NuGet drops it).
	- major.minor.patch differs from MajorVersion, MinorVersion and PatchVersion of Directory.Build.props of the checked-out commit, which is the commit the release tags.
	A release branch release/X.Y declares the exact version; main declares the major only.
	- The version has a suffix other than 'rc' or 'rc.<something>' and the release is not marked as a pre-release. A release candidate may be marked either way.
	- The title of the release names a version with a suffix that is not the version of the tag. A title without such a version is not read further.
	- The version has no suffix (a stable release) and database/postgresql/frozen-scripts.json is not marked frozen, or does not exist. A suffix, 'rc' included, is not checked.

	EXIT CODE
	0 when the release fits its version; 1 otherwise.

.PARAMETER Tag
	The tag of the release.

.PARAMETER ReleaseName
	The title of the release; may be empty.

.PARAMETER Prerelease
	Whether the release is marked as a pre-release: 'true' or 'false', as the workflow context writes it.

.PARAMETER PropsPath
	The file that declares MajorVersion, MinorVersion and PatchVersion. Default: Directory.Build.props at the repository root.

.PARAMETER FrozenManifestPath
	The manifest of the published database scripts. Default: database/postgresql/frozen-scripts.json at the repository root. A missing file counts as not frozen.

.PARAMETER OutputPath
	The file the outputs are appended to, one name=value line each. Default: the file GITHUB_OUTPUT names; without one the outputs are only printed.

.PARAMETER SelfTest
	Run the checks of the script itself against releases that fit and releases that do not, and exit 0 when they all hold.

.EXAMPLE
	./scripts/pwsh/Get-ReleaseVersion.ps1 -Tag v3.0.0-alpha.1 -Prerelease true
	Prints and writes major=3, minor=0, patch=0, suffix=alpha.1 and version=3.0.0-alpha.1.

.EXAMPLE
	./scripts/pwsh/Get-ReleaseVersion.ps1 -SelfTest
	Checks the rules of the script.
#>

[CmdletBinding()]
param(
	[string]$Tag,
	[string]$ReleaseName,
	[ValidateSet('true', 'false')]
	[string]$Prerelease = 'false',
	[string]$PropsPath,
	[string]$FrozenManifestPath,
	[string]$OutputPath,
	[switch]$SelfTest
);

Set-StrictMode -Version Latest;
$ErrorActionPreference = 'Stop';

# One identifier of a pre-release suffix: a number without a leading zero, or letters, digits and hyphens with at least one that is no digit.
$identifier = '(?:0|[1-9]\d*|\d*[A-Za-z-][0-9A-Za-z-]*)';
$number = '(?:0|[1-9]\d*)';
$suffix = "$identifier(?:\.$identifier)*";
$tagPattern = "^v?(?<major>$number)\.(?<minor>$number)\.(?<patch>$number)(?:-(?<suffix>$suffix))?\z";
$titlePattern = "(?<![0-9A-Za-z.])v?(?<version>$number\.$number\.$number-$suffix)";

function Get-DeclaredVersion {
	param([Parameter(Mandatory)][string]$Path)

	$document = [System.Xml.XmlDocument]::new();
	$document.XmlResolver = $null;
	$document.Load((Resolve-Path -LiteralPath $Path).ProviderPath);
	$parts = foreach ($name in 'MajorVersion', 'MinorVersion', 'PatchVersion') {
		$nodes = @($document.SelectNodes("/Project/PropertyGroup/$name"));
		if ($nodes.Count -ne 1) {
			throw "'$Path' declares $name $($nodes.Count) times; this script reads exactly one.";
		}

		$nodes[0].InnerText.Trim();
	}

	return $parts -join '.';
}

# Whether the manifest of the published database scripts is marked frozen; a missing file is not.
function Get-ManifestFrozen {
	param([Parameter(Mandatory)][string]$Path)

	if (-not (Test-Path -LiteralPath $Path)) {
		return $false;
	}

	$manifest = Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json -AsHashtable;

	return ($manifest -is [System.Collections.IDictionary]) -and ($manifest['frozen'] -is [bool]) -and $manifest['frozen'];
}

# The version of a release, or the reason it does not fit: Problems is empty exactly when Version is set.
function Resolve-Release {
	param(
		[Parameter(Mandatory)][AllowEmptyString()][string]$Tag,
		[AllowEmptyString()][string]$ReleaseName,
		[Parameter(Mandatory)][bool]$IsPrerelease,
		[Parameter(Mandatory)][string]$DeclaredVersion,
		[Parameter(Mandatory)][bool]$ManifestFrozen
	)

	$problems = [System.Collections.Generic.List[string]]::new();
	$match = [regex]::Match($Tag, $tagPattern);
	if (-not $match.Success) {
		$problems.Add("the tag '$Tag' is not a version such as 3.0.0 or v3.0.0-alpha.1");
		return [pscustomobject]@{ Problems = $problems; Version = $null };
	}

	$version = [ordered]@{
		major = $match.Groups['major'].Value;
		minor = $match.Groups['minor'].Value;
		patch = $match.Groups['patch'].Value;
		suffix = $match.Groups['suffix'].Value;
	};
	$text = "$($version.major).$($version.minor).$($version.patch)" + $(if ($version.suffix) { "-$($version.suffix)" } else { '' });
	$version['version'] = $text;

	$numbers = "$($version.major).$($version.minor).$($version.patch)";
	if ($numbers -cne $DeclaredVersion) {
		$problems.Add("'$Tag' is version $numbers, and Directory.Build.props of the tagged commit declares $($DeclaredVersion): tag a commit of release/$($version.major).$($version.minor) that declares $numbers");
	}

	if ($version.suffix -and $version.suffix -notmatch '^rc(\.|\z)' -and -not $IsPrerelease) {
		$problems.Add("'$text' carries the suffix '$($version.suffix)': mark the release as a pre-release (only a release candidate, rc.*, may be a full release)");
	}

	if (-not $version.suffix -and -not $ManifestFrozen) {
		$problems.Add("the release is stable, and database/postgresql/frozen-scripts.json is not frozen: run scripts/pwsh/Update-FrozenScripts.ps1 -Freeze and commit it");
	}

	foreach ($named in [regex]::Matches([string]$ReleaseName, $titlePattern)) {
		if ($named.Groups['version'].Value -cne $text) {
			$problems.Add("the release title names '$($named.Groups['version'].Value)', and the tag says '$text'");
		}
	}

	return [pscustomobject]@{ Problems = $problems; Version = $(if ($problems.Count -eq 0) { $version } else { $null }) };
}

function Invoke-SelfTest {
	$cases = @(
		@{ Tag = '3.0.0'; Name = ''; Pre = $false; Version = '3.0.0' }
		@{ Tag = 'v3.1.2'; Name = 'Third line'; Pre = $false; Declared = '3.1.2'; Version = '3.1.2' }
		@{ Tag = '3.0.0'; Name = '3.0.0'; Pre = $true; Version = '3.0.0' }
		@{ Tag = '3.0.0-alpha.1'; Name = ''; Pre = $true; Version = '3.0.0-alpha.1' }
		@{ Tag = 'v3.0.0-alpha.1'; Name = '3.0.0-alpha.1 - first preview'; Pre = $true; Version = '3.0.0-alpha.1' }
		@{ Tag = '3.0.0-rc.1'; Name = ''; Pre = $false; Version = '3.0.0-rc.1' }
		@{ Tag = '3.0.0-rc'; Name = ''; Pre = $true; Version = '3.0.0-rc' }
		@{ Tag = '3.0.0-alpha.1'; Name = ''; Pre = $false; Version = $null }
		@{ Tag = '3.0.0-rc1'; Name = ''; Pre = $false; Version = $null }
		@{ Tag = '4.0.0'; Name = ''; Pre = $false; Version = $null }
		@{ Tag = '3.0.1'; Name = ''; Pre = $false; Version = $null }
		@{ Tag = '3.1.0-alpha.1'; Name = ''; Pre = $true; Version = $null }
		@{ Tag = '3.0.0'; Name = '3.0.0-beta.2'; Pre = $true; Version = $null }
		@{ Tag = '3.0.0-alpha.2'; Name = '3.0.0-alpha.1'; Pre = $true; Version = $null }
		@{ Tag = '3.0'; Name = ''; Pre = $false; Version = $null }
		@{ Tag = '3.0.0+build.1'; Name = ''; Pre = $false; Version = $null }
		@{ Tag = '3.0.0-01'; Name = ''; Pre = $true; Version = $null }
		@{ Tag = "3.0.0`n"; Name = ''; Pre = $false; Version = $null }
		@{ Tag = ''; Name = ''; Pre = $false; Version = $null }
		@{ Tag = '3.0.0'; Name = ''; Pre = $false; Frozen = $false; Version = $null }
		@{ Tag = 'v3.1.2'; Name = ''; Pre = $false; Frozen = $false; Declared = '3.1.2'; Version = $null }
		@{ Tag = '3.0.0'; Name = ''; Pre = $false; Frozen = $true; Version = '3.0.0' }
		@{ Tag = '3.0.0-alpha.1'; Name = ''; Pre = $true; Frozen = $false; Version = '3.0.0-alpha.1' }
		@{ Tag = '3.0.0-rc.1'; Name = ''; Pre = $false; Frozen = $false; Version = '3.0.0-rc.1' }
	);

	$failed = 0;
	foreach ($case in $cases) {
		$frozen = if ($case.ContainsKey('Frozen')) { $case.Frozen } else { $true };
		$declared = if ($case.ContainsKey('Declared')) { $case.Declared } else { '3.0.0' };
		$result = Resolve-Release -Tag $case.Tag -ReleaseName $case.Name -IsPrerelease $case.Pre -DeclaredVersion $declared -ManifestFrozen $frozen;
		$got = if ($null -ne $result.Version) { $result.Version['version'] } else { $null };
		$label = "tag '$($case.Tag)', title '$($case.Name)', pre-release $($case.Pre), declared $declared, manifest frozen $frozen";
		if ($got -cne $case.Version -or ($null -eq $case.Version -and $result.Problems.Count -eq 0)) {
			Write-Host "FAIL $label : got '$got', expected '$($case.Version)'. $($result.Problems -join '; ')";
			$failed++;
		}
		else {
			Write-Host "ok   $label";
		}
	}

	return $failed;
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

if (-not $PropsPath) {
	$PropsPath = Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'Directory.Build.props';
}

if (-not $FrozenManifestPath) {
	$FrozenManifestPath = Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'database/postgresql/frozen-scripts.json';
}

$result = Resolve-Release -Tag ([string]$Tag) -ReleaseName $ReleaseName -IsPrerelease ($Prerelease -eq 'true') -DeclaredVersion (Get-DeclaredVersion -Path $PropsPath) -ManifestFrozen (Get-ManifestFrozen -Path $FrozenManifestPath);
if ($result.Problems.Count -gt 0) {
	foreach ($problem in $result.Problems) {
		Write-Host "::error title=Release version::$problem";
	}

	exit 1;
}

if (-not $OutputPath) {
	$OutputPath = $env:GITHUB_OUTPUT;
}

foreach ($name in $result.Version.Keys) {
	$line = "$name=$($result.Version[$name])";
	Write-Host $line;
	if ($OutputPath) {
		Add-Content -LiteralPath $OutputPath -Value $line;
	}
}

exit 0;
