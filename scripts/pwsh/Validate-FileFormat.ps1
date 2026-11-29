# ----------------------------------------------------------------------------------
# Copyright (c) 2026 Sailesh Bellamkonda.
# Licensed under the MIT License. See LICENSE file in the project root for full license information.
# ----------------------------------------------------------------------------------

<#
.SYNOPSIS
	Comprehensive file format validation script for source code standards compliance.

.DESCRIPTION
	This script recursively scans C#, MSBuild, SQL (and .pgsql), and project files to validate:

	1. FILE ENCODING (UTF-8): Ensures all files use UTF-8 encoding without BOM
		- Reports files with UTF-8 BOM (Byte Order Mark)
		- Reports files with invalid UTF-8 encoding

	2. LINE ENDINGS (CRLF): Ensures all files use CRLF (Windows-style) line endings
		- Reports files with LF-only (Unix-style) endings
		- Reports files with mixed CRLF and LF endings
		- Reports files with non-standard line endings (CR-only, etc.)

	3. INDENTATION STYLE (TABS): Ensures all files use tab-based indentation
		- Reports lines with 2+ consecutive spaces at the start
		- Reports whitespace-only lines containing spaces
		- Reports mixed indentation (tabs followed by spaces)

	4. FINAL NEWLINE: Ensures all files end with a proper empty newline
		- Reports empty files (0 bytes)
		- Reports files ending with newline but missing final empty line
		- Reports files that don't end with any newline character

	All checks are performed in a single pass for efficiency.

.PARAMETER Recurse
	If specified, enables recursive directory scanning. Defaults to current directory.

.NOTES
	Enforces .editorconfig rules:
	- end_of_line = crlf
	- indent_style = tab
	- insert_final_newline = true

	Excludes:
	- Build output directories (bin/obj)
	- Auto-generated MSBuild files (*.g.props, *.g.targets)
	- Generated configuration files
	- Dependency trees (node_modules)

.EXAMPLE
	.\Validate-FileFormat.ps1
	Validates all C#, MSBuild, SQL (and .pgsql), and project files in the current directory
#>

# Capture the current working directory as the root for recursive scanning
$root = Get-Location;

# Display scan start message to user
Write-Host "╔════════════════════════════════════════════════════════════════════════════╗" -ForegroundColor Cyan;
Write-Host "║                   FILE FORMAT VALIDATION SCAN STARTING                     ║" -ForegroundColor Cyan;
Write-Host "╚════════════════════════════════════════════════════════════════════════════╝" -ForegroundColor Cyan;
Write-Host "";
Write-Host "Checking:" -ForegroundColor Cyan;
Write-Host "  ✓ File Encoding (UTF-8, no BOM)" -ForegroundColor Cyan;
Write-Host "  ✓ Line Endings (CRLF)" -ForegroundColor Cyan;
Write-Host "  ✓ Indentation Style (Tabs)" -ForegroundColor Cyan;
Write-Host "  ✓ Final Newline" -ForegroundColor Cyan;
Write-Host "";

# Initialize violation counters for each category
$violations = @{
	LineEndingLF = 0;
	LineEndingMixed = 0;
	LineEndingOther = 0;
	IndentationSpaces = 0;
	IndentationMixed = 0;
	FinalNewlineEmpty = 0;
	FinalNewlineNone = 0;
	FinalNewlineMissing = 0;
	EncodingWithBOM = 0;
	EncodingInvalid = 0;
};

# Initialize tracking for which files have been reported
$filesWithViolations = @{};

# Helper function to report violations
function Report-Violation {
	param(
		[string]$FilePath,
		[string]$RelativePath,
		[string]$ViolationType,
		[string]$Message,
		[string]$Color = "Yellow"
	)

	# Create file entry if it doesn't exist
	if (-not $filesWithViolations.ContainsKey($FilePath)) {
		$filesWithViolations[$FilePath] = @{
			Displayed = $false;
			Violations = @();
		};
	}

	# Store the violation
	$filesWithViolations[$FilePath].Violations += @{
		Type = $ViolationType;
		Message = $Message;
		Color = $Color;
	};
}

# Helper function to display file violations
function Display-FileViolations {
	param(
		[string]$FilePath,
		[string]$RelativePath
	)

	$fileEntry = $filesWithViolations[$FilePath];

	if (-not $fileEntry.Displayed) {
		Write-Host "FILE: $RelativePath" -ForegroundColor Yellow;

		# Group violations by type for organized display
		$violationsByType = $fileEntry.Violations | Group-Object -Property Type;

		foreach ($typeGroup in $violationsByType) {
			Write-Host "  [$($typeGroup.Name)]" -ForegroundColor Gray;
			foreach ($violation in $typeGroup.Group) {
				Write-Host "    • $($violation.Message)" -ForegroundColor Gray;
			}
		}

		Write-Host "";
		$fileEntry.Displayed = $true;
	}
}

# File Discovery Pipeline:
# 1. Get-ChildItem: Recursively find all .cs, .props, .targets, .csproj, SQL (and .pgsql) files
# 2. Where-Object: Filter out build artifacts and auto-generated files
# 3. ForEach-Object: Validate each file
Get-ChildItem -Path $root -Include @("*.cs", "*.props", "*.targets", "*.csproj", "*.sql", "*.pgsql", "*.ps1") -Recurse -File -ErrorAction SilentlyContinue | Where-Object {
	# Exclude paths containing:
	# - bin/Debug, bin/Release, obj/Debug, obj/Release (build output directories; either path separator)
	# - *.g.props, *.g.targets (auto-generated MSBuild files in bin/obj)
	# - node_modules (third-party dependency trees; their formatting is not this repository's to enforce,
	#   and reporting on them would bury real violations under thousands of vendored files)
	$_.FullName -notmatch '(?:bin|obj)[\\/](?:(?:Debug|Release)|(?:.+?\.g\.(?:props|targets)$))' -and
	$_.FullName -notmatch '(?:^|[\\/])node_modules[\\/]'
} | ForEach-Object {
	# Store the full file path for reporting
	$file = $_.FullName;
	$relativePath = $file.Replace($root, "").TrimStart('\');

	try {
		# Read the entire file in binary mode to preserve exact line ending characters
		$fileBytes = [System.IO.File]::ReadAllBytes($file);
		$content = [System.Text.Encoding]::UTF8.GetString($fileBytes);

		# ═══════════════════════════════════════════════════════════════════════════
		# CHECK 1: ENCODING VALIDATION
		# ═══════════════════════════════════════════════════════════════════════════

		if ($fileBytes.Length -gt 0) {
			# Check for UTF-8 BOM (EF BB BF)
			if ($fileBytes.Length -ge 3 -and $fileBytes[0] -eq 0xEF -and $fileBytes[1] -eq 0xBB -and $fileBytes[2] -eq 0xBF) {
				Report-Violation -FilePath $file -RelativePath $relativePath `
					-ViolationType "ENCODING" `
					-Message "File has UTF-8 BOM (Byte Order Mark)" -Color "Yellow";
				$violations.EncodingWithBOM++;
			}
			# Validate UTF-8 encoding by decoding the bytes strictly: the default decoder substitutes U+FFFD for an invalid
			# sequence, so a round trip through it always matches; a decoder that throws on an invalid sequence does not.
			else {
				try {
					$strictUtf8 = New-Object System.Text.UTF8Encoding($false, $true);
					[void]$strictUtf8.GetString($fileBytes);
				}
				catch {
					Report-Violation -FilePath $file -RelativePath $relativePath `
						-ViolationType "ENCODING" `
						-Message "File is not valid UTF-8 (decoding error)" -Color "Red";
					$violations.EncodingInvalid++;
				}
			}
		}

		# ═══════════════════════════════════════════════════════════════════════════
		# CHECK 2: FINAL NEWLINE VALIDATION
		# ═══════════════════════════════════════════════════════════════════════════

		if ($content.Length -eq 0) {
			# Empty file
			Report-Violation -FilePath $file -RelativePath $relativePath `
				-ViolationType "FINAL NEWLINE" `
				-Message "Empty file (0 bytes)" -Color "Yellow";
			$violations.FinalNewlineEmpty++;
		}
		else {
			# Check if file ends with proper newline structure
			if ($content[-1] -ne "`n") {
				# File does not end with any newline character
				Report-Violation -FilePath $file -RelativePath $relativePath `
					-ViolationType "FINAL NEWLINE" `
					-Message "No newline character at end of file" -Color "Yellow";
				$violations.FinalNewlineNone++;
			}
			elseif ($content.Length -gt 1 -and $content[-2] -ne "`n" -and $content[-2] -ne "`r") {
				# File ends with \n but not preceded by another newline
				Report-Violation -FilePath $file -RelativePath $relativePath `
					-ViolationType "FINAL NEWLINE" `
					-Message "Missing empty line before final newline" -Color "Yellow";
				$violations.FinalNewlineMissing++;
			}
			# Else: File correctly ends with empty newline - validation passed
		}

		# ═══════════════════════════════════════════════════════════════════════════
		# CHECK 3: LINE ENDINGS VALIDATION
		# ═══════════════════════════════════════════════════════════════════════════

		if ($content.Length -gt 0) {
			# Track line ending statistics for this file
			$hasCRLF = $content -match '\r\n';
			$hasLF = $content -match '(?<!\r)\n';  # LF not preceded by CR
			$hasCR = $content -match '\r(?!\n)';   # CR not followed by LF (orphaned CR)

			# Determine the type of line ending violation
			if ($hasLF -and -not $hasCRLF -and -not $hasCR) {
				# VIOLATION TYPE 1: File uses only LF (Unix-style) line endings
				Report-Violation -FilePath $file -RelativePath $relativePath `
					-ViolationType "LINE ENDING" `
					-Message "Uses LF (Unix-style) line endings only" -Color "Yellow";
				$violations.LineEndingLF++;
			}
			elseif ($hasCRLF -and $hasLF) {
				# VIOLATION TYPE 2: File has mixed CRLF and LF line endings
				Report-Violation -FilePath $file -RelativePath $relativePath `
					-ViolationType "LINE ENDING" `
					-Message "Contains mixed CRLF and LF line endings" -Color "Red";
				$violations.LineEndingMixed++;
			}
			elseif ($hasLF -or $hasCR) {
				# VIOLATION TYPE 3: File uses other non-standard line endings
				if ($hasCR -and -not $hasCRLF -and -not $hasLF) {
					Report-Violation -FilePath $file -RelativePath $relativePath `
						-ViolationType "LINE ENDING" `
						-Message "Uses CR-only (Mac Classic) line endings" -Color "Red";
				}
				elseif ($hasCR) {
					Report-Violation -FilePath $file -RelativePath $relativePath `
						-ViolationType "LINE ENDING" `
						-Message "Contains CR characters (possible corruption)" -Color "Red";
				}
				$violations.LineEndingOther++;
			}
		}

		# ═══════════════════════════════════════════════════════════════════════════
		# CHECK 4: INDENTATION VALIDATION
		# ═══════════════════════════════════════════════════════════════════════════

		if ($content.Length -gt 0) {
			$lines = $content -split '\r?\n|\r' | ForEach-Object { $_ };
			$lineNumber = 0;
			$hasIndentationViolation = $false;
			$indentationViolationDetails = @();

			foreach ($line in $lines) {
				$lineNumber++;

				# Skip completely empty lines
				if ($line.Length -eq 0) {
					continue;
				}

				# VIOLATION TYPE 1: Whitespace-only lines containing spaces
				if ($line -match '^\s+$' -and $line -match ' ') {
					$indentationViolationDetails += "Line $lineNumber : whitespace-only with spaces";
					$violations.IndentationSpaces++;
					$hasIndentationViolation = $true;
				}
				# VIOLATION TYPE 2: Lines starting with 2+ consecutive spaces
				elseif ($line -match '^[ ]{2,}') {
					$indentationViolationDetails += "Line $lineNumber : leading spaces";
					$violations.IndentationSpaces++;
					$hasIndentationViolation = $true;
				}
				# VIOLATION TYPE 3: Mixed indentation (tabs followed by spaces)
				elseif ($line -match '^\t+ +\S') {
					$indentationViolationDetails += "Line $lineNumber : mixed tabs and spaces";
					$violations.IndentationMixed++;
					$hasIndentationViolation = $true;
				}
			}

			if ($hasIndentationViolation) {
				# Report up to first 3 violation details
				for ($i = 0; $i -lt [Math]::Min(3, $indentationViolationDetails.Count); $i++) {
					Report-Violation -FilePath $file -RelativePath $relativePath `
						-ViolationType "INDENTATION" `
						-Message $indentationViolationDetails[$i] -Color "Yellow";
				}

				if ($indentationViolationDetails.Count -gt 3) {
					Report-Violation -FilePath $file -RelativePath $relativePath `
						-ViolationType "INDENTATION" `
						-Message "... and $($indentationViolationDetails.Count - 3) more violations" -Color "Gray";
				}
			}
		}
	}
	catch {
		# Handle file read errors gracefully
		Write-Host "ERROR reading file: $relativePath" -ForegroundColor Red;
		Write-Host "  $($_.Exception.Message)" -ForegroundColor Red;
		Write-Host "";
	}
}

# ═══════════════════════════════════════════════════════════════════════════════
# DISPLAY RESULTS
# ═══════════════════════════════════════════════════════════════════════════════

Write-Host "╔════════════════════════════════════════════════════════════════════════════╗" -ForegroundColor Cyan;
Write-Host "║                            VALIDATION RESULTS                              ║" -ForegroundColor Cyan;
Write-Host "╚════════════════════════════════════════════════════════════════════════════╝" -ForegroundColor Cyan;
Write-Host "";

# Display all violations
if ($filesWithViolations.Count -gt 0) {
	foreach ($filePath in $filesWithViolations.Keys | Sort-Object) {
		$relativePath = $filePath.Replace($root, "").TrimStart('\');
		Display-FileViolations -FilePath $filePath -RelativePath $relativePath;
	}
}

# Display summary statistics
Write-Host "╔════════════════════════════════════════════════════════════════════════════╗" -ForegroundColor Cyan;
Write-Host "║                              SUMMARY REPORT                                ║" -ForegroundColor Cyan;
Write-Host "╚════════════════════════════════════════════════════════════════════════════╝" -ForegroundColor Cyan;
Write-Host "";

Write-Host "Encoding Violations:" -ForegroundColor Cyan;
Write-Host "  UTF-8 with BOM:                 $($violations.EncodingWithBOM) file(s)" -ForegroundColor $(if ($violations.EncodingWithBOM -gt 0) { "Yellow" } else { "Green" });
Write-Host "  Invalid UTF-8:                  $($violations.EncodingInvalid) file(s)" -ForegroundColor $(if ($violations.EncodingInvalid -gt 0) { "Red" } else { "Green" });
Write-Host "";

Write-Host "Line Ending Violations:" -ForegroundColor Cyan;
Write-Host "  LF-only (Unix-style):           $($violations.LineEndingLF) file(s)" -ForegroundColor $(if ($violations.LineEndingLF -gt 0) { "Yellow" } else { "Green" });
Write-Host "  Mixed CRLF/LF:                  $($violations.LineEndingMixed) file(s)" -ForegroundColor $(if ($violations.LineEndingMixed -gt 0) { "Red" } else { "Green" });
Write-Host "  Other non-standard:             $($violations.LineEndingOther) file(s)" -ForegroundColor $(if ($violations.LineEndingOther -gt 0) { "Red" } else { "Green" });
Write-Host "";

Write-Host "Indentation Violations:" -ForegroundColor Cyan;
Write-Host "  Space-based indentation:        $($violations.IndentationSpaces) violation(s)" -ForegroundColor $(if ($violations.IndentationSpaces -gt 0) { "Yellow" } else { "Green" });
Write-Host "  Mixed tab/space indentation:    $($violations.IndentationMixed) violation(s)" -ForegroundColor $(if ($violations.IndentationMixed -gt 0) { "Yellow" } else { "Green" });
Write-Host "";

Write-Host "Final Newline Violations:" -ForegroundColor Cyan;
Write-Host "  Empty files:                    $($violations.FinalNewlineEmpty) file(s)" -ForegroundColor $(if ($violations.FinalNewlineEmpty -gt 0) { "Yellow" } else { "Green" });
Write-Host "  Missing newline at end:         $($violations.FinalNewlineNone) file(s)" -ForegroundColor $(if ($violations.FinalNewlineNone -gt 0) { "Yellow" } else { "Green" });
Write-Host "  Missing empty final line:       $($violations.FinalNewlineMissing) file(s)" -ForegroundColor $(if ($violations.FinalNewlineMissing -gt 0) { "Yellow" } else { "Green" });
Write-Host "";

# Calculate total violations
$totalFiles = $filesWithViolations.Count;
$totalViolations = $violations.Values | Measure-Object -Sum | Select-Object -ExpandProperty Sum;

Write-Host "╔════════════════════════════════════════════════════════════════════════════╗" -ForegroundColor Cyan;
if ($totalViolations -eq 0) {
	Write-Host "║                                                                          ✓ ║" -ForegroundColor Green;
	Write-Host "║                    ALL FILES COMPLY WITH STANDARDS!                      ✓ ║" -ForegroundColor Green;
	Write-Host "║                                                                          ✓ ║" -ForegroundColor Green;
}
else {
	$message = "Found $totalViolations violation(s) in $totalFiles file(s)";
	$padding = 70 - $message.Length;
	$leftPadding = [Math]::Floor($padding / 2);
	$rightPadding = $padding - $leftPadding;
	Write-Host ("║" + " " * $leftPadding + "✗  " + $message + "  ✗" + " " * $rightPadding + "║") -ForegroundColor Red;
}
Write-Host "╚════════════════════════════════════════════════════════════════════════════╝" -ForegroundColor Cyan;
Write-Host "";

# Exit with appropriate code
exit $(if ($totalViolations -eq 0) { 0 } else { 1 });
