# ----------------------------------------------------------------------------------
# Copyright (c) 2026 Sailesh Bellamkonda.
# Licensed under the MIT License. See LICENSE file in the project root for full license information.
# ----------------------------------------------------------------------------------

<#
.SYNOPSIS
	Extracts one component's section from the repository's THIRD-PARTY-NOTICES.md for packaging.

.DESCRIPTION
	Reads the intro (everything before the first level-2 "## " heading) plus the single section whose heading
	text exactly matches -SectionHeading, and writes both to -OutputPath. Run at NuGet pack time so a package
	ships only the third-party notice relevant to it, instead of the whole repository-wide file.

	Fails with a non-zero exit code if no section — or more than one — matches -SectionHeading, so a renamed,
	removed, or duplicated heading in the source file breaks the pack build instead of silently shipping an
	empty or wrong notices file.

.PARAMETER SourcePath
	Path to the repository-root THIRD-PARTY-NOTICES.md.

.PARAMETER SectionHeading
	The exact text of the "## " heading to extract, without the leading "## ".

.PARAMETER OutputPath
	Path to write the extracted intro + section to. The parent directory is created if it doesn't exist.

.EXAMPLE
	.\New-PackageThirdPartyNotices.ps1 -SourcePath ..\..\THIRD-PARTY-NOTICES.md `
		-SectionHeading "SAP Connector for Microsoft .NET 3.1 (NCo 3.1)" `
		-OutputPath obj\Release\net10.0-windows\THIRD-PARTY-NOTICES.md
#>

[CmdletBinding()]
param(
	[Parameter(Mandatory = $true)]
	[string]$SourcePath,

	[Parameter(Mandatory = $true)]
	[string]$SectionHeading,

	[Parameter(Mandatory = $true)]
	[string]$OutputPath
)

if (-not (Test-Path -LiteralPath $SourcePath)) {
	Write-Error "Source notices file not found: $SourcePath";
	exit 1;
}

# Strip HTML comments first (maintainer-only notes must never reach a shipped package, e.g. "keep sections free
# of internal detail" is itself only meaningful to someone editing this file).
$raw = [regex]::Replace((Get-Content -LiteralPath $SourcePath -Raw), '(?s)<!--.*?-->', '');
$lines = $raw -split "`r?`n";

# Split into the intro (every line before the first "## " heading) and one block per "## " section. A "## " line
# inside a fenced code block is content, not a heading.
$introLines = [System.Collections.Generic.List[string]]::new();
$sections = [System.Collections.Generic.List[pscustomobject]]::new();
$currentHeading = $null;
$currentLines = [System.Collections.Generic.List[string]]::new();
$inFence = $false;

foreach ($line in $lines) {
	if ($line -match '^\s*(```|~~~)') {
		$inFence = -not $inFence;
	}

	if (-not $inFence -and $line -match '^## (.+)$') {
		if ($null -ne $currentHeading) {
			$sections.Add([pscustomobject]@{ Heading = $currentHeading; Lines = $currentLines });
		}

		$currentHeading = $Matches[1].Trim();
		$currentLines = [System.Collections.Generic.List[string]]::new();
		$currentLines.Add($line);
	}
	elseif ($null -eq $currentHeading) {
		$introLines.Add($line);
	}
	else {
		$currentLines.Add($line);
	}
}

if ($null -ne $currentHeading) {
	$sections.Add([pscustomobject]@{ Heading = $currentHeading; Lines = $currentLines });
}

$matched = @($sections | Where-Object { $_.Heading -eq $SectionHeading });

if ($matched.Count -eq 0) {
	$available = ($sections | ForEach-Object { $_.Heading }) -join '; ';
	Write-Error "No '## $SectionHeading' section found in $SourcePath. Available headings: $available";
	exit 1;
}

if ($matched.Count -gt 1) {
	Write-Error "Multiple '## $SectionHeading' sections found in $SourcePath — headings must be unique.";
	exit 1;
}

$outputLines = @($introLines) + @($matched[0].Lines);

# Collapse runs of blank lines to one (a stripped comment block leaves its surrounding blank lines behind), then
# trim leading/trailing blank lines so the generated file doesn't carry the source's spacing artifacts.
$collapsed = [System.Collections.Generic.List[string]]::new();
$previousWasBlank = $false;
foreach ($line in $outputLines) {
	$isBlank = [string]::IsNullOrWhiteSpace($line);
	if ($isBlank -and $previousWasBlank) {
		continue;
	}

	$collapsed.Add($line);
	$previousWasBlank = $isBlank;
}
$outputLines = $collapsed.ToArray();

while ($outputLines.Count -gt 0 -and [string]::IsNullOrWhiteSpace($outputLines[0])) {
	$outputLines = $outputLines[1..($outputLines.Count - 1)];
}
while ($outputLines.Count -gt 0 -and [string]::IsNullOrWhiteSpace($outputLines[-1])) {
	$outputLines = $outputLines[0..($outputLines.Count - 2)];
}

$outputDirectory = Split-Path -Path $OutputPath -Parent;
if ($outputDirectory -and -not (Test-Path -LiteralPath $outputDirectory)) {
	New-Item -ItemType Directory -Path $outputDirectory -Force | Out-Null;
}

Set-Content -LiteralPath $OutputPath -Value ($outputLines -join [Environment]::NewLine) -Encoding utf8NoBOM;

Write-Host "Generated $OutputPath from the '## $SectionHeading' section of $SourcePath" -ForegroundColor Green;
exit 0;
