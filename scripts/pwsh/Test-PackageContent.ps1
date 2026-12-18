# ----------------------------------------------------------------------------------
# Copyright (c) 2026 Sailesh Bellamkonda.
# Licensed under the MIT License. See LICENSE file in the project root for full license information.
# ----------------------------------------------------------------------------------

<#
.SYNOPSIS
	Package content check: opens the packed .nupkg files and fails when a file that package-content.json lists is missing or empty, when a package has no read-me, icon, license or product tag, or when a GoldBull assembly has no PDB.

.DESCRIPTION
	The UI packages carry files that nothing compiles: fonts and their licence files, style sheets, scripts, the MSBuild files that make a consumer serve them, the font
	notices and a read-me. The samples use project references, so a package that lost one of them still builds and passes every test. The script is dependency free
	(PowerShell 7, no module, no tool). It finds the package of every id of the list in -PackageDirectory, opens it and compares.

	WHAT FAILS
	- A listed package is not in the directory, or more than one version of it is.
	- A listed file is not in the package, or is empty.
	- The list names a read-me and the package lacks it, or its .nuspec does not declare it.
	- The list names a dependency range and the .nuspec does not declare the dependency with exactly that range.
	- In any package of the directory, listed or not: the .nuspec declares no read-me, or the package lacks the one it declares, or it is empty.
	- In any package of the directory, listed or not: the .nuspec does not declare the icon package-icon.png (the logo of the repository), or the package lacks it, or it is empty.
	- In any package of the directory, listed or not: the .nuspec declares no license expression 'MIT' (a license file is not one).
	- In any package of the directory, listed or not: the package lacks LICENSE at its root, or it is empty.
	- In any package of the directory, listed or not: the .nuspec tags lack 'GoldBull', or hold no tag besides it.
	- In any package of the directory, listed or not: a lib/**/GoldBull.*.dll or analyzers/**/GoldBull.*.dll has no .pdb of the same name beside it, or the .pdb is empty.
	Symbols ship in the package (portable PDB, no symbol package). A third-party assembly and a satellite assembly (*.resources.dll, which has no PDB) are not checked.

	The list is kept in step with the files of the projects by the architecture tests.

	EXIT CODE
	0 when every listed package holds everything the list says and every GoldBull assembly has its PDB; 1 otherwise.

.PARAMETER PackageDirectory
	The directory with the *.nupkg files (not searched below). Default: artifacts/nupkg below the repository root, where the pack job of CI writes them.

.PARAMETER ManifestPath
	The list. Default: package-content.json at the repository root.

.PARAMETER RepositoryRoot
	The repository root. Default: two levels above this script.

.PARAMETER SelfTest
	Run the checks of the script itself against packages generated from the list, with one file removed at a time, and against packages with assemblies with and without
	their PDB, and exit 0 when they all hold. -PackageDirectory is not used.

.EXAMPLE
	./scripts/pwsh/Test-PackageContent.ps1 -PackageDirectory artifacts/nupkg
	Checks the packages in artifacts/nupkg against package-content.json.

.EXAMPLE
	./scripts/pwsh/Test-PackageContent.ps1 -SelfTest
	Checks that the script reports each file of the list when a package lacks it, and a library or analyzer assembly that has no PDB.
#>

[CmdletBinding()]
param(
	[string]$PackageDirectory,
	[string]$ManifestPath,
	[string]$RepositoryRoot,
	[switch]$SelfTest
);

Set-StrictMode -Version Latest;
$ErrorActionPreference = 'Stop';

Add-Type -AssemblyName System.IO.Compression.FileSystem;

function Read-Manifest {
	param([Parameter(Mandatory)][string]$Path)

	if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
		throw "The list '$Path' does not exist.";
	}

	$manifest = Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json -AsHashtable;
	if ($manifest['schema'] -ne 1) {
		throw "'$Path' has schema '$($manifest['schema'])'; this script reads schema 1.";
	}

	if (-not $manifest.ContainsKey('packages') -or $manifest['packages'].Count -eq 0) {
		throw "'$Path' lists no package.";
	}

	foreach ($id in $manifest['packages'].Keys) {
		$package = $manifest['packages'][$id];
		if (-not $package.ContainsKey('files') -or @($package['files']).Count -eq 0) {
			throw "'$Path' lists no file for '$id'.";
		}
	}

	return $manifest;
}

# The entry, and the .nuspec value, of the icon that every package carries.
$iconEntry = 'package-icon.png';

# PackageMetadataRuleTests pins the same identifier to the title of the LICENSE file.
$licenseExpression = 'MIT';
$licenseEntry = 'LICENSE';

# Everything a package must hold: its listed files and, where the list names one, its read-me.
function Get-RequiredFiles {
	param([Parameter(Mandatory)]$Expected)

	$files = @($Expected['files']);
	if ($Expected.ContainsKey('readme')) {
		$files += $Expected['readme'];
	}

	return $files;
}

# Reads the id and the declared read-me, icon, license, tags and dependencies from the .nuspec of a package, and the length of each of its entries.
function Read-Package {
	param([Parameter(Mandatory)][string]$Path)

	$archive = [System.IO.Compression.ZipFile]::OpenRead($Path);
	try {
		$entries = [System.Collections.Generic.Dictionary[string, long]]::new([System.StringComparer]::Ordinal);
		$nuspec = $null;
		foreach ($entry in $archive.Entries) {
			$name = [System.Uri]::UnescapeDataString($entry.FullName);
			$entries[$name] = $entry.Length;
			if (-not $name.Contains('/') -and $name.EndsWith('.nuspec', [System.StringComparison]::OrdinalIgnoreCase)) {
				$nuspec = $entry;
			}
		}

		if ($null -eq $nuspec) {
			throw "'$Path' holds no .nuspec.";
		}

		$document = [System.Xml.XmlDocument]::new();
		$document.XmlResolver = $null;
		$stream = $nuspec.Open();
		try {
			$document.Load($stream);
		}
		finally {
			$stream.Dispose();
		}

		$metadata = "/*[local-name()='package']/*[local-name()='metadata']";
		$id = $document.SelectSingleNode("$metadata/*[local-name()='id']");
		$readme = $document.SelectSingleNode("$metadata/*[local-name()='readme']");
		$icon = $document.SelectSingleNode("$metadata/*[local-name()='icon']");

		$license = $document.SelectSingleNode("$metadata/*[local-name()='license']");
		$tags = $document.SelectSingleNode("$metadata/*[local-name()='tags']");

		$dependencies = @{};
		foreach ($dependency in $document.SelectNodes("$metadata/*[local-name()='dependencies']//*[local-name()='dependency']")) {
			$dependencies[$dependency.GetAttribute('id')] += @($dependency.GetAttribute('version'));
		}

		return [pscustomobject]@{
			Dependencies = $dependencies;
			LicenseType = $(if ($null -ne $license) { $license.GetAttribute('type') } else { '' });
			License = $(if ($null -ne $license) { $license.InnerText.Trim() } else { '' });
			Tags = @(if ($null -ne $tags) { $tags.InnerText -split '[;\s]+' | Where-Object { $_ } });
			Id = $(if ($null -ne $id) { $id.InnerText.Trim() } else { '' });
			Readme = $(if ($null -ne $readme) { $readme.InnerText.Trim() } else { '' });
			Icon = $(if ($null -ne $icon) { $icon.InnerText.Trim() } else { '' });
			Entries = $entries;
		};
	}
	finally {
		$archive.Dispose();
	}
}

function Invoke-Check {
	param(
		[Parameter(Mandatory)]$Manifest,
		[Parameter(Mandatory)][string]$Directory
	)

	$problems = [System.Collections.Generic.List[string]]::new();
	$passed = [System.Collections.Generic.List[string]]::new();
	if (-not (Test-Path -LiteralPath $Directory -PathType Container)) {
		$problems.Add("the package directory '$Directory' does not exist");
		return [pscustomobject]@{ Problems = $problems; Passed = $passed };
	}

	$archives = @(Get-ChildItem -LiteralPath $Directory -File -Filter '*.nupkg' | Where-Object { $_.Name -notlike '*.symbols.nupkg' });
	foreach ($id in @($Manifest['packages'].Keys | Sort-Object)) {
		$expected = $Manifest['packages'][$id];

		# '<id>.<digit>' keeps an id apart from a longer one that starts with it; the id in the .nuspec then decides.
		$pattern = '^' + [regex]::Escape($id) + '\.\d';
		$found = @($archives | Where-Object { $_.Name -match $pattern } | ForEach-Object { Read-Package -Path $_.FullName } | Where-Object { $_.Id -eq $id });
		if ($found.Count -eq 0) {
			$problems.Add("there is no package '$id' in '$Directory'");
			continue;
		}

		if ($found.Count -gt 1) {
			$problems.Add("$($found.Count) packages '$id' are in '$Directory'; remove the ones of earlier packs");
			continue;
		}

		$package = $found[0];
		$required = @(Get-RequiredFiles -Expected $expected);
		$before = $problems.Count;
		foreach ($file in $required) {
			if (-not $package.Entries.ContainsKey($file)) {
				$problems.Add("$($id): the package lacks '$file'");
			}
			elseif ($package.Entries[$file] -eq 0) {
				$problems.Add("$($id): '$file' is empty in the package");
			}
		}

		if ($expected.ContainsKey('readme') -and $package.Readme -cne $expected['readme']) {
			$problems.Add("$($id): the .nuspec does not declare '$($expected['readme'])' as the read-me");
		}

		if ($expected.ContainsKey('dependencies')) {
			foreach ($dependency in @($expected['dependencies'].Keys | Sort-Object)) {
				$range = $expected['dependencies'][$dependency];
				$declared = @(if ($package.Dependencies.ContainsKey($dependency)) { $package.Dependencies[$dependency] });
				if ($declared.Count -eq 0 -or @($declared | Where-Object { $_ -cne $range }).Count -gt 0) {
					$problems.Add("$($id): the .nuspec does not depend on '$dependency' with the range '$range' (found '$($declared -join "', '")')");
				}
			}
		}

		if ($problems.Count -eq $before) {
			$passed.Add("ok   $id ($($required.Count) files)");
		}
	}

	# Symbols ship in the package: every GoldBull assembly under lib/ or analyzers/, in every package of the directory (the list or not), has a non-empty PDB beside it.
	# A third-party assembly and a satellite assembly (*.resources.dll, which has none) are not checked.
	$assemblies = 0;
	$before = $problems.Count;
	$readmes = [System.Collections.Generic.List[string]]::new();
	$icons = [System.Collections.Generic.List[string]]::new();
	$licenses = [System.Collections.Generic.List[string]]::new();
	$licenseFiles = [System.Collections.Generic.List[string]]::new();
	$tagLists = [System.Collections.Generic.List[string]]::new();
	foreach ($archive in @($archives | Sort-Object -Property Name)) {
		$package = Read-Package -Path $archive.FullName;

		# Every package, listed or not, shows a read-me on its page.
		if (-not $package.Readme) {
			$readmes.Add("$($package.Id): the .nuspec declares no read-me");
		}
		elseif (-not $package.Entries.ContainsKey($package.Readme) -or $package.Entries[$package.Readme] -eq 0) {
			$readmes.Add("$($package.Id): the read-me '$($package.Readme)' is missing or empty");
		}

		# Every package, listed or not, carries the logo of the repository as its icon.
		if ($package.Icon -cne $iconEntry) {
			$icons.Add("$($package.Id): the .nuspec declares $(if ($package.Icon) { "the icon '$($package.Icon)'" } else { 'no icon' }), not '$iconEntry'");
		}
		elseif (-not $package.Entries.ContainsKey($iconEntry) -or $package.Entries[$iconEntry] -eq 0) {
			$icons.Add("$($package.Id): the icon '$iconEntry' is missing or empty");
		}

		if ($package.LicenseType -cne 'expression' -or $package.License -cne $licenseExpression) {
			$licenses.Add("$($package.Id): the .nuspec declares no license expression '$licenseExpression'");
		}

		if (-not $package.Entries.ContainsKey($licenseEntry) -or $package.Entries[$licenseEntry] -eq 0) {
			$licenseFiles.Add("$($package.Id): the package lacks $licenseEntry");
		}

		if ($package.Tags -cnotcontains 'GoldBull') {
			$tagLists.Add("$($package.Id): the tags lack 'GoldBull'");
		}
		elseif (@($package.Tags | Where-Object { $_ -cne 'GoldBull' }).Count -eq 0) {
			$tagLists.Add("$($package.Id): the tags hold only 'GoldBull'");
		}

		foreach ($name in @($package.Entries.Keys | Sort-Object)) {
			if ($name -notmatch '(?i)^(lib|analyzers)/(.+/)?GoldBull\.[^/]+\.dll$' -or $name -match '(?i)\.resources\.dll$') {
				continue;
			}

			$assemblies++;
			$pdb = $name.Substring(0, $name.Length - '.dll'.Length) + '.pdb';
			if (-not $package.Entries.ContainsKey($pdb)) {
				$problems.Add("$($package.Id): '$name' has no '$pdb' beside it");
			}
			elseif ($package.Entries[$pdb] -eq 0) {
				$problems.Add("$($package.Id): '$pdb' is empty in the package");
			}
		}
	}

	if ($problems.Count -eq $before) {
		$passed.Add("ok   $assemblies GoldBull assembly(ies) under lib/ and analyzers/ have a PDB beside them");
	}

	if ($readmes.Count -eq 0) {
		$passed.Add("ok   $($archives.Count) package(s) have a read-me");
	}
	else {
		$problems.AddRange($readmes);
	}

	if ($icons.Count -eq 0) {
		$passed.Add("ok   $($archives.Count) package(s) have the icon '$iconEntry'");
	}
	else {
		$problems.AddRange($icons);
	}

	if ($licenses.Count -eq 0) {
		$passed.Add("ok   $($archives.Count) package(s) declare the license expression '$licenseExpression'");
	}
	else {
		$problems.AddRange($licenses);
	}

	if ($licenseFiles.Count -eq 0) {
		$passed.Add("ok   $($archives.Count) package(s) hold $licenseEntry");
	}
	else {
		$problems.AddRange($licenseFiles);
	}

	if ($tagLists.Count -eq 0) {
		$passed.Add("ok   $($archives.Count) package(s) have the tag 'GoldBull' and another");
	}
	else {
		$problems.AddRange($tagLists);
	}

	return [pscustomobject]@{ Problems = $problems; Passed = $passed };
}

function Add-FixtureEntry {
	param(
		[Parameter(Mandatory)]$Archive,
		[Parameter(Mandatory)][string]$Name,
		[Parameter(Mandatory)][AllowEmptyString()][string]$Content
	)

	$writer = [System.IO.StreamWriter]::new($Archive.CreateEntry($Name).Open());
	try {
		$writer.Write($Content);
	}
	finally {
		$writer.Dispose();
	}
}

function New-FixturePackage {
	param(
		[Parameter(Mandatory)][string]$Directory,
		[Parameter(Mandatory)][string]$Id,
		[Parameter(Mandatory)][AllowEmptyCollection()][string[]]$Files,
		[string]$Version = '1.0.0',
		[AllowEmptyString()][string]$Readme = 'README.md',
		[string]$EmptyFile,
		[AllowEmptyString()][string]$Icon = $iconEntry,
		# The read-me is one of -Files already, or is to be missing.
		[switch]$NoReadmeEntry,
		# The icon is one of -Files already, or is to be missing.
		[switch]$NoIconEntry,
		[AllowEmptyString()][string]$LicenseType = 'expression',
		[AllowEmptyString()][string]$License = $licenseExpression,
		[AllowEmptyString()][string]$Tags = 'GoldBull fixture',
		# The package is to lack LICENSE.
		[switch]$NoLicenseEntry,
		# Dependency id to version range, as the .nuspec is to declare them.
		[System.Collections.IDictionary]$Dependencies = @{}
	)

	if ($Readme -and -not $NoReadmeEntry -and $Files -cnotcontains $Readme) {
		$Files = @($Files) + $Readme;
	}

	if ($Icon -and -not $NoIconEntry -and $Files -cnotcontains $Icon) {
		$Files = @($Files) + $Icon;
	}

	if (-not $NoLicenseEntry -and $Files -cnotcontains $licenseEntry) {
		$Files = @($Files) + $licenseEntry;
	}

	$archive = [System.IO.Compression.ZipFile]::Open((Join-Path $Directory "$Id.$Version.nupkg"), [System.IO.Compression.ZipArchiveMode]::Create);
	try {
		$declared = if ($Readme) { "<readme>$Readme</readme>" } else { '' };
		$declaredIcon = if ($Icon) { "<icon>$Icon</icon>" } else { '' };
		$declaredLicense = if ($License) { "<license type=`"$LicenseType`">$License</license>" } else { '' };
		$declaredTags = if ($Tags) { "<tags>$Tags</tags>" } else { '' };
		$declaredDependencies = (@($Dependencies.Keys | ForEach-Object { "<dependency id=`"$_`" version=`"$($Dependencies[$_])`" />" })) -join '';
		if ($declaredDependencies) {
			$declaredDependencies = "<dependencies><group targetFramework=`"net10.0`">$declaredDependencies</group></dependencies>";
		}

		$nuspec = "<?xml version=`"1.0`" encoding=`"utf-8`"?><package xmlns=`"http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd`"><metadata><id>$Id</id><version>$Version</version>$declared$declaredIcon$declaredLicense$declaredTags$declaredDependencies</metadata></package>";
		Add-FixtureEntry -Archive $archive -Name "$Id.nuspec" -Content $nuspec;
		foreach ($file in $Files) {
			Add-FixtureEntry -Archive $archive -Name $file -Content $(if ($file -ceq $EmptyFile) { '' } else { 'x' });
		}
	}
	finally {
		$archive.Dispose();
	}
}

# Writes a directory with every package of the list, complete except for what the other arguments change in the package -Target.
function New-FixtureDirectory {
	param(
		[Parameter(Mandatory)]$Manifest,
		[Parameter(Mandatory)][string]$Root,
		[string]$Target,
		[string]$Remove,
		[string]$Empty,
		[switch]$Undeclared,
		[switch]$Omit,
		# Replaces the listed dependencies of the target.
		[System.Collections.IDictionary]$Dependencies
	)

	$directory = Join-Path $Root ([guid]::NewGuid().ToString('N'));
	[void](New-Item -ItemType Directory -Path $directory);
	foreach ($id in $Manifest['packages'].Keys) {
		$expected = $Manifest['packages'][$id];
		$files = @(Get-RequiredFiles -Expected $expected);
		$listsReadme = $expected.ContainsKey('readme');
		$readme = if ($listsReadme) { $expected['readme'] } else { 'README.md' };
		$emptyFile = '';
		$declared = if ($expected.ContainsKey('dependencies')) { $expected['dependencies'] } else { @{} };
		if ($id -eq $Target) {
			if ($Omit) {
				continue;
			}

			$files = @($files | Where-Object { $_ -cne $Remove });
			$emptyFile = $Empty;
			if ($Undeclared) {
				$readme = '';
			}

			if ($null -ne $Dependencies) {
				$declared = $Dependencies;
			}
		}

		New-FixturePackage -Directory $directory -Id $id -Files $files -Readme $readme -EmptyFile $emptyFile -NoReadmeEntry:$listsReadme -Dependencies $declared;
	}

	return $directory;
}

# Returns the number of cases that did not behave.
function Invoke-SelfTest {
	param([Parameter(Mandatory)]$Manifest)

	$work = Join-Path ([System.IO.Path]::GetTempPath()) ('package-content-selftest-' + [guid]::NewGuid().ToString('N'));
	[void](New-Item -ItemType Directory -Path $work);
	try {
		# A case with an empty message must pass; any other must report a problem that holds the message.
		$cases = [System.Collections.Generic.List[hashtable]]::new();
		$cases.Add(@{ Name = 'complete packages pass'; Directory = (New-FixtureDirectory -Manifest $Manifest -Root $work); Message = '' });

		$ids = @($Manifest['packages'].Keys | Sort-Object);
		foreach ($id in $ids) {
			$expected = $Manifest['packages'][$id];
			$required = @(Get-RequiredFiles -Expected $expected);
			foreach ($file in $required) {
				$cases.Add(@{ Name = "$id without $file fails"; Directory = (New-FixtureDirectory -Manifest $Manifest -Root $work -Target $id -Remove $file); Message = "$($id): the package lacks '$file'" });
			}

			$first = $required[0];
			$cases.Add(@{ Name = "$id with an empty file fails"; Directory = (New-FixtureDirectory -Manifest $Manifest -Root $work -Target $id -Empty $first); Message = "$($id): '$first' is empty" });
			$cases.Add(@{ Name = "$id missing altogether fails"; Directory = (New-FixtureDirectory -Manifest $Manifest -Root $work -Target $id -Omit); Message = "there is no package '$id'" });
			if ($expected.ContainsKey('readme')) {
				$cases.Add(@{ Name = "$id with an undeclared read-me fails"; Directory = (New-FixtureDirectory -Manifest $Manifest -Root $work -Target $id -Undeclared); Message = "$($id): the .nuspec does not declare" });
			}

			if ($expected.ContainsKey('dependencies')) {
				foreach ($dependency in @($expected['dependencies'].Keys | Sort-Object)) {
					$message = "$($id): the .nuspec does not depend on '$dependency' with the range";
					$open = [hashtable]::new($expected['dependencies']);
					$open[$dependency] = '1.0.0';
					$cases.Add(@{ Name = "$id with an open range of $dependency fails"; Directory = (New-FixtureDirectory -Manifest $Manifest -Root $work -Target $id -Dependencies $open); Message = $message });
					$without = [hashtable]::new($expected['dependencies']);
					$without.Remove($dependency);
					$cases.Add(@{ Name = "$id without the dependency $dependency fails"; Directory = (New-FixtureDirectory -Manifest $Manifest -Root $work -Target $id -Dependencies $without); Message = $message });
				}
			}
		}

		$id = $ids[0];
		$files = @(Get-RequiredFiles -Expected $Manifest['packages'][$id]);

		$directory = New-FixtureDirectory -Manifest $Manifest -Root $work -Target $id -Omit;
		New-FixturePackage -Directory $directory -Id "$id.9Extra" -Files $files;
		$cases.Add(@{ Name = 'a package with a longer id does not stand in'; Directory = $directory; Message = "there is no package '$id'" });

		$directory = New-FixtureDirectory -Manifest $Manifest -Root $work;
		New-FixturePackage -Directory $directory -Id $id -Files $files -Version '1.0.1';
		$cases.Add(@{ Name = 'two versions of a package fail'; Directory = $directory; Message = "2 packages '$id'" });

		# A package of its own beside the complete ones, holding assemblies: the symbol rule applies to every package of the directory, listed or not.
		$symbolCases = @(
			@{ Name = 'a library without its PDB fails'; Files = @('lib/net10.0/GoldBull.Fixture.dll'); Empty = ''; Message = "'lib/net10.0/GoldBull.Fixture.dll' has no 'lib/net10.0/GoldBull.Fixture.pdb' beside it" },
			@{ Name = 'an analyzer without its PDB fails'; Files = @('analyzers/dotnet/cs/GoldBull.Fixture.dll'); Empty = ''; Message = "'analyzers/dotnet/cs/GoldBull.Fixture.dll' has no 'analyzers/dotnet/cs/GoldBull.Fixture.pdb' beside it" },
			@{ Name = 'a library with an empty PDB fails'; Files = @('lib/net10.0/GoldBull.Fixture.dll', 'lib/net10.0/GoldBull.Fixture.pdb'); Empty = 'lib/net10.0/GoldBull.Fixture.pdb'; Message = "'lib/net10.0/GoldBull.Fixture.pdb' is empty" },
			@{ Name = 'a library and an analyzer with their PDBs pass'; Files = @('lib/net10.0/GoldBull.Fixture.dll', 'lib/net10.0/GoldBull.Fixture.pdb', 'analyzers/dotnet/cs/GoldBull.Fixture.dll', 'analyzers/dotnet/cs/GoldBull.Fixture.pdb'); Empty = ''; Message = '' },
			@{ Name = 'a third-party assembly without a PDB passes'; Files = @('lib/net10.0/Other.Library.dll', 'analyzers/dotnet/cs/Other.Analyzer.dll'); Empty = ''; Message = '' },
			@{ Name = 'a satellite assembly without a PDB passes'; Files = @('lib/net10.0/de/GoldBull.Fixture.resources.dll'); Empty = ''; Message = '' }
		);
		foreach ($symbolCase in $symbolCases) {
			$directory = New-FixtureDirectory -Manifest $Manifest -Root $work;
			New-FixturePackage -Directory $directory -Id 'GoldBull.Fixture.Symbols' -Files $symbolCase['Files'] -EmptyFile $symbolCase['Empty'];
			$cases.Add(@{ Name = $symbolCase['Name']; Directory = $directory; Message = $symbolCase['Message'] });
		}

		$readmeCases = @(
			@{ Name = 'a package that declares no read-me fails'; Readme = ''; Empty = ''; Omit = $false; Message = 'the .nuspec declares no read-me' },
			@{ Name = 'a package without the read-me it declares fails'; Readme = 'README.md'; Empty = ''; Omit = $true; Message = "the read-me 'README.md' is missing or empty" },
			@{ Name = 'a package with an empty read-me fails'; Readme = 'README.md'; Empty = 'README.md'; Omit = $false; Message = "the read-me 'README.md' is missing or empty" }
		);
		foreach ($readmeCase in $readmeCases) {
			$directory = New-FixtureDirectory -Manifest $Manifest -Root $work;
			New-FixturePackage -Directory $directory -Id 'GoldBull.Fixture.Readme' -Files @('other.txt') -Readme $readmeCase['Readme'] -EmptyFile $readmeCase['Empty'] -NoReadmeEntry:$readmeCase['Omit'];
			$cases.Add(@{ Name = $readmeCase['Name']; Directory = $directory; Message = $readmeCase['Message'] });
		}

		$iconCases = @(
			@{ Name = 'a package that declares no icon fails'; Icon = ''; Empty = ''; Omit = $false; Message = 'the .nuspec declares no icon' },
			@{ Name = 'a package that declares another icon fails'; Icon = 'logo.png'; Empty = ''; Omit = $false; Message = "the .nuspec declares the icon 'logo.png'" },
			@{ Name = 'a package without the icon it declares fails'; Icon = $iconEntry; Empty = ''; Omit = $true; Message = "the icon '$iconEntry' is missing or empty" },
			@{ Name = 'a package with an empty icon fails'; Icon = $iconEntry; Empty = $iconEntry; Omit = $false; Message = "the icon '$iconEntry' is missing or empty" }
		);
		foreach ($iconCase in $iconCases) {
			$directory = New-FixtureDirectory -Manifest $Manifest -Root $work;
			New-FixturePackage -Directory $directory -Id 'GoldBull.Fixture.Icon' -Files @('other.txt') -Icon $iconCase['Icon'] -EmptyFile $iconCase['Empty'] -NoIconEntry:$iconCase['Omit'];
			$cases.Add(@{ Name = $iconCase['Name']; Directory = $directory; Message = $iconCase['Message'] });
		}

		$noExpression = "the .nuspec declares no license expression '$licenseExpression'";
		$metadataCases = @(
			@{ Name = 'a package with the license expression, LICENSE and two tags passes'; Arguments = @{}; Message = '' },
			@{ Name = 'a package that declares no license fails'; Arguments = @{ License = '' }; Message = $noExpression },
			@{ Name = 'a package that declares a license file fails'; Arguments = @{ LicenseType = 'file'; License = $licenseEntry }; Message = $noExpression },
			@{ Name = 'a package that declares another license fails'; Arguments = @{ License = 'Apache-2.0' }; Message = $noExpression },
			@{ Name = 'a package without LICENSE fails'; Arguments = @{ NoLicenseEntry = $true }; Message = "the package lacks $licenseEntry" },
			@{ Name = 'a package with an empty LICENSE fails'; Arguments = @{ EmptyFile = $licenseEntry }; Message = "the package lacks $licenseEntry" },
			@{ Name = 'a package tagged GoldBull only fails'; Arguments = @{ Tags = 'GoldBull' }; Message = "the tags hold only 'GoldBull'" },
			@{ Name = 'a package without the GoldBull tag fails'; Arguments = @{ Tags = 'fixture' }; Message = "the tags lack 'GoldBull'" },
			@{ Name = 'a package without tags fails'; Arguments = @{ Tags = '' }; Message = "the tags lack 'GoldBull'" }
		);
		foreach ($metadataCase in $metadataCases) {
			$directory = New-FixtureDirectory -Manifest $Manifest -Root $work;
			$arguments = $metadataCase['Arguments'];
			New-FixturePackage -Directory $directory -Id 'GoldBull.Fixture.Metadata' -Files @('other.txt') @arguments;
			$cases.Add(@{ Name = $metadataCase['Name']; Directory = $directory; Message = $metadataCase['Message'] });
		}

		$cases.Add(@{ Name = 'a missing directory fails'; Directory = (Join-Path $work 'nowhere'); Message = 'does not exist' });

		$failed = 0;
		foreach ($case in $cases) {
			$message = $case['Message'];
			$problems = @((Invoke-Check -Manifest $Manifest -Directory $case['Directory']).Problems);
			$ok = if ($message) { @($problems | Where-Object { $_.Contains($message) }).Count -gt 0 } else { $problems.Count -eq 0 };
			Write-Host "$(if ($ok) { 'ok  ' } else { 'FAIL' }) $($case['Name'])";
			if (-not $ok) {
				$failed++;
				$problems | ForEach-Object { Write-Host "       $_" };
			}
		}

		Write-Host "$($cases.Count) case(s), $failed failed.";
		return $failed;
	}
	finally {
		Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue;
	}
}

if (-not $RepositoryRoot) {
	$RepositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path;
}

if (-not $ManifestPath) {
	$ManifestPath = Join-Path $RepositoryRoot 'package-content.json';
}

$manifest = Read-Manifest -Path $ManifestPath;

if ($SelfTest) {
	if ((Invoke-SelfTest -Manifest $manifest) -eq 0) {
		Write-Host 'Package content check self-test passed.' -ForegroundColor Green;
		exit 0;
	}

	Write-Host 'Package content check self-test FAILED.' -ForegroundColor Red;
	exit 1;
}

if (-not $PackageDirectory) {
	$PackageDirectory = Join-Path $RepositoryRoot 'artifacts/nupkg';
}

$outcome = Invoke-Check -Manifest $manifest -Directory $PackageDirectory;
$outcome.Passed | ForEach-Object { Write-Host $_ };
if ($outcome.Problems.Count -gt 0) {
	Write-Host 'Package content check FAILED:' -ForegroundColor Red;
	$outcome.Problems | ForEach-Object { Write-Host "  $_" -ForegroundColor Red };
	exit 1;
}

Write-Host 'Package content check passed.' -ForegroundColor Green;
exit 0;
