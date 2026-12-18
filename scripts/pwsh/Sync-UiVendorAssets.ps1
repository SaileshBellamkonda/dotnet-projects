# ----------------------------------------------------------------------------------
# Copyright (c) 2026 Sailesh Bellamkonda.
# Licensed under the MIT License. See LICENSE file in the project root for full license information.
# ----------------------------------------------------------------------------------

<#
.SYNOPSIS
	Regenerates the third-party scripts that the UI component kit serves itself: the CodeMirror modules of the code editor
	and the ECharts bundle of the charts, under src/foundation/Ui/wwwroot/vendor.

.DESCRIPTION
	Every package is pinned below by exact version and by the integrity hash the npm registry publishes for its tarball. The
	script reads the tarballs (downloaded from the registry, or taken from -SourcePath without any network), checks each
	hash and the licence the package declares, and only then replaces the vendor folder. Nothing of a package is run, and
	no package manager is involved, so no install script runs. A build never calls this script and needs no network: the
	result is committed.

	The files keep the upstream bytes with two exceptions: the bare module names in the import and export statements of the
	CodeMirror modules ("@codemirror/state") are rewritten to relative addresses, so that a browser resolves them below the
	vendor folder; and one line of @codemirror/view is replaced (see $cspNonceUpstream below), so that the editor can take
	the nonce of the page for its style element from window.lumeoCdn.cspNonce. The script fails when that line is not there.

	The code editor asks for its modules as "<base>/@codemirror/state@6", without an extension, where the base is the
	address of the vendor's codemirror folder. The modules it asks for are therefore stored under exactly those names, and
	the kit's project file maps the names to the JavaScript content type. The other modules are ordinary .js files. Each
	module has one address, so a page loads one copy of @codemirror/state.

	VENDORED_VERSIONS lists every package (version, licence, tarball integrity) and every file (SHA-256). Running the script
	again with the same pins writes the same bytes.

.PARAMETER SourcePath
	Optional folder that already holds the tarballs, named as "npm pack" names them (codemirror-state-6.7.6.tgz). When
	omitted they are downloaded from registry.npmjs.org into a temporary folder that is removed afterwards.

.PARAMETER DestinationPath
	Optional vendor folder to write. Defaults to src/foundation/Ui/wwwroot/vendor under the repository root.

.EXAMPLE
	.\Sync-UiVendorAssets.ps1
	Downloads the pinned packages and rewrites the vendor folder.

.EXAMPLE
	.\Sync-UiVendorAssets.ps1 -SourcePath ~/tarballs -DestinationPath /tmp/try/vendor
	Writes into a scratch folder from local tarballs, to compare with the working tree.
#>

[CmdletBinding()]
param(
	[Parameter(Mandatory = $false)]
	[string]$SourcePath,

	[Parameter(Mandatory = $false)]
	[string]$DestinationPath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
if (-not $DestinationPath) {
	$DestinationPath = Join-Path $repositoryRoot 'src' 'foundation' 'Ui' 'wwwroot' 'vendor'
}
$DestinationPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($DestinationPath)

# A package with a Module is a CodeMirror module: its entry file is stored under that name and its imports are rewritten.
# Files lists further tarball members that are copied byte for byte, as "member inside package/" = "file below vendor/".
function New-Pin([string]$Name, [string]$Version, [string]$Licence, [string]$Integrity, [string]$Entry, [string]$Module, [hashtable]$Files) {
	$short = $Name.TrimStart('@').Replace('/', '-')
	if ($Module) {
		$Files = @{ 'LICENSE' = "codemirror/licenses/$short.txt" }
	}

	[pscustomobject]@{
		Name      = $Name
		Version   = $Version
		Licence   = $Licence
		Integrity = $Integrity
		Entry     = $Entry
		Module    = $Module
		Files     = $Files
		Tarball   = "$short-$Version.tgz"
		Uri       = "https://registry.npmjs.org/$Name/-/$($Name.Split('/')[-1])-$Version.tgz"
	}
}

$pins = @(
	New-Pin '@codemirror/autocomplete' '6.20.4' 'MIT' 'sha512-yF8RhOf2SXlg00+qtupzLhrglcas61boqaONiNcbPIebHCpJocpqTBA6dyrtUrQO47hqyTdeob/3XnYilT7TaQ==' 'dist/index.js' 'codemirror/@codemirror/autocomplete@6'
	New-Pin '@codemirror/commands' '6.11.2' 'MIT' 'sha512-NbH6Q9lmcXvf9s5/mMJIwL2Hjl2NEdsN/dDlezGnaFOQgNZ59dT7ndKUf21/PIjJacD/Ti2Ifi4TsBkO6WHvsg==' 'dist/index.js' 'codemirror/@codemirror/commands@6'
	New-Pin '@codemirror/lang-json' '6.0.2' 'MIT' 'sha512-x2OtO+AvwEHrEwR0FyyPtfDUiloG3rnVTSZV1W8UteaLL8/MajQd8DpvUb2YVzC+/T18aSDv0H9mu+xw0EStoQ==' 'dist/index.js' 'codemirror/@codemirror/lang-json@6'
	New-Pin '@codemirror/language' '6.13.1' 'MIT' 'sha512-zfvU2r3TyylQLMj/te+5CnQ0rSqZi8B1oTCBbQkagcLW4Xc6imab6qN+pEJhsuNOLaJqiRyBXp9UhWA1DhVvDw==' 'dist/index.js' 'codemirror/@codemirror/language@6'
	New-Pin '@codemirror/search' '6.7.3' 'MIT' 'sha512-pD3bONMUhzkg4+cTpk3mkh3UAveJbZ5fhqPlRhYsP7mgBPEGhyy+8aUvy7Nggsc8MlZMkS1SKGzC7iFGh4YkUw==' 'dist/index.js' 'codemirror/@codemirror/search@6'
	New-Pin '@codemirror/state' '6.7.6' 'MIT' 'sha512-kAz+AncRtKuIknedxT1bq4XwXv4UowhbkHU1myPrtVb/jZtImWuV5BXzv5vK6i3kYACsdiZiQKFQQ5Mq7elW8w==' 'dist/index.js' 'codemirror/@codemirror/state@6'
	New-Pin '@codemirror/streamparser' '6.0.0' 'MIT' 'sha512-JTFPF6xrfjt0mnfGPgzcLiMwYmvIyNaoizp8BYzv8FE8KrT6GBGDZ190rtt+O7Wke3gG/MFHyiY9YGNeimof4w==' 'dist/index.js' 'codemirror/@codemirror/streamparser.js'
	New-Pin '@codemirror/theme-one-dark' '6.1.3' 'MIT' 'sha512-NzBdIvEJmx6fjeremiGp3t/okrLPYT0d9orIc7AFun8oZcRk58aejkqhv6spnz4MLAevrKNPMQYXEWMg4s+sKA==' 'dist/index.js' 'codemirror/@codemirror/theme-one-dark@6'
	New-Pin '@codemirror/view' '6.44.2' 'MIT' 'sha512-7yxTh7+iCbxIV9QCJAVlkYjWV/TCHD0zmLIaIR3NOb47YpCWwVUuFUnHwkRC3z+8cXNgeJzrCy4QtlR3fVt5kg==' 'dist/index.js' 'codemirror/@codemirror/view@6'
	New-Pin '@lezer/common' '1.5.7' 'MIT' 'sha512-3+3PN+M/3xSjrlQz8/wBPOl+JYGJ+G37ZszHfnhphFwj41qPUPxsz4WEic3ZyVpL23rX1qefaGqz0lA7jGUqwg==' 'dist/index.js' 'codemirror/@lezer/common.js'
	New-Pin '@lezer/highlight' '1.2.5' 'MIT' 'sha512-O1GMVKgtf5YspFaRzpmqkVgMtIk2HG9uMAbH6wdAIdNh3TVzCsch/+cRi+6l2//UGDKe6NB9BW3cvuR5ezMQ0w==' 'dist/index.js' 'codemirror/@lezer/highlight@1'
	New-Pin '@lezer/json' '1.0.3' 'MIT' 'sha512-BP9KzdF9Y35PDpv04r0VeSTKDeox5vVr3efE7eBbx3r4s3oNLfunchejZhjArmeieBH+nVOpgIiBJpEAv8ilqQ==' 'dist/index.js' 'codemirror/@lezer/json.js'
	New-Pin '@lezer/lr' '1.4.13' 'MIT' 'sha512-Ez6qF9rXdnR/7hTcA6kHq1uTcPV+17hyUFjiHBVYNi0a81TgbkC0SwiNvxcuUMkvX7phuhTHo+QAXh9L2kjGdg==' 'dist/index.js' 'codemirror/@lezer/lr.js'
	New-Pin '@marijn/find-cluster-break' '1.0.4' 'MIT' 'sha512-Wy0V7+SGUjnF9/TkiM1hKVDPj7jKXduPNboMVtHTA8dySMURWqfg/JZ9E2Sq8JgSJmkl7k7Qe9FLeMSrSraWmQ==' 'src/index.js' 'codemirror/@marijn/find-cluster-break.js'
	New-Pin 'crelt' '1.0.7' 'MIT' 'sha512-aK6BbWfhf4U/wCcLHKPJl/xa6VkVstRaPywWtMKGwuOLc/wZTyQYuoxgvZnNsBvv7Kg3YTBQYYBCggcviQczuA==' 'index.js' 'codemirror/crelt.js'
	New-Pin 'style-mod' '4.1.5' 'MIT' 'sha512-WQ2llCZa9sZSkJA+aOwpg5DkfbAXFKGh//t3MRTBeruFiSBC+GXUmbBzrw3bXyboCWAbtCW9InDfBsXrRD/rAg==' 'src/style-mod.js' 'codemirror/style-mod.js'
	New-Pin 'w3c-keyname' '2.2.8' 'MIT' 'sha512-dpojBhNsCNN7T82Tm7k26A6G9ML3NkhDsnw9n/eoxSRlVBB4CEtIQ/KTCLI2Fwf3ataSXRhYFkQi3SlnFwPvPQ==' 'index.js' 'codemirror/w3c-keyname.js'
	# The bundle has zrender (BSD-3-Clause) and tslib (0BSD, whose notice it carries itself) built in.
	New-Pin 'echarts' '5.6.0' 'Apache-2.0' 'sha512-oTbVTsXfKuEhxftHqL5xprgLoc0k7uScAwtryCgWF6hPYFLRwOUHiFmHGCBKP5NPFNkDVopOieyUqYGH8Fa3kA==' -Files @{
		'dist/echarts.min.js' = 'echarts/echarts.min.js'
		'LICENSE'             = 'echarts/LICENSE.txt'
		'NOTICE'              = 'echarts/NOTICE.txt'
		'licenses/LICENSE-d3' = 'echarts/LICENSE-d3.txt'
	}
	New-Pin 'zrender' '5.6.1' 'BSD-3-Clause' 'sha512-OFXkDJKcrlx5su2XbzJvj/34Q3m6PvyCZkVPHGYpcCJ52ek4U/ymZyfuV1nKE23AyBJ51E/6Yr0mhZ7xGTO4ag==' -Files @{
		'LICENSE' = 'echarts/LICENSE-zrender.txt'
	}
)

# The one change to the code of a module. The facet that holds the nonce of the editor's style element is empty unless an
# extension sets it, and the package of the code editor sets none, so a content security policy that allows styles by nonce
# would block the editor's styles. The patched line falls back to the nonce that the document of the host puts on
# window.lumeoCdn.cspNonce; a page without one gets the empty string, as upstream.
$cspNonceUpstream = 'EditorView.cspNonce = /*@__PURE__*/Facet.define({ combine: values => values.length ? values[0] : "" });'
$cspNonceComment = "// GoldBull patch: when no extension gives a nonce, the facet takes window.lumeoCdn.cspNonce, which the document of the host sets from`n// the nonce of its own script, so that the style element of the editor carries the nonce of the page. The rest is the upstream line.`n"
$cspNonceReplacement = $cspNonceComment + 'EditorView.cspNonce = /*@__PURE__*/Facet.define({ combine: values => values.length ? values[0] : ((typeof window != "undefined" && window.lumeoCdn && window.lumeoCdn.cspNonce) || "") });'

# The address of every module below vendor/, by its package name.
$modules = @{}
foreach ($pin in $pins | Where-Object Module) {
	$modules[$pin.Name] = $pin.Module
}

# An import or export statement with a module name: the clause, the quote and the name.
$statement = [regex]::new('(?m)^(?<lead>[ \t]*(?:(?:import|export)\b[\w$*{},\s]*?\bfrom|import)[ \t]*)(?<quote>[''"])(?<name>[^''"\r\n]+)\k<quote>')

function Resolve-Import([string]$Importer, [string]$Name) {
	if (-not $modules.ContainsKey($Name)) {
		throw "The module '$Importer' imports '$Name', which is not pinned. Add the package to the table."
	}

	$from = Split-Path -Parent (Join-Path $DestinationPath $Importer)
	$relative = [System.IO.Path]::GetRelativePath($from, (Join-Path $DestinationPath $modules[$Name])).Replace('\', '/')
	if ($relative.StartsWith('.')) { $relative } else { "./$relative" }
}

function Read-Tarball([string]$Path) {
	$entries = @{}
	$file = [System.IO.File]::OpenRead($Path)
	try {
		$gzip = [System.IO.Compression.GZipStream]::new($file, [System.IO.Compression.CompressionMode]::Decompress)
		$reader = [System.Formats.Tar.TarReader]::new($gzip)
		while ($null -ne ($entry = $reader.GetNextEntry())) {
			if ($null -eq $entry.DataStream) { continue }
			$buffer = [System.IO.MemoryStream]::new()
			$entry.DataStream.CopyTo($buffer)
			$entries[$entry.Name] = $buffer.ToArray()
		}
	}
	finally {
		$file.Dispose()
	}

	$entries
}

$utf8 = [System.Text.UTF8Encoding]::new($false)
$output = [System.Collections.Generic.SortedDictionary[string, object]]::new([System.StringComparer]::Ordinal)
$downloads = $null

try {
	if (-not $SourcePath) {
		$downloads = Join-Path ([System.IO.Path]::GetTempPath()) ('ui-vendor-' + [guid]::NewGuid().ToString('N'))
		$null = New-Item -ItemType Directory -Path $downloads
	}

	foreach ($pin in $pins) {
		if ($downloads) {
			$tarball = Join-Path $downloads $pin.Tarball
			Invoke-WebRequest -Uri $pin.Uri -OutFile $tarball
		}
		else {
			$tarball = Join-Path $SourcePath $pin.Tarball
		}

		$tarball = (Resolve-Path -LiteralPath $tarball).Path
		$stream = [System.IO.File]::OpenRead($tarball)
		try {
			$integrity = 'sha512-' + [Convert]::ToBase64String([System.Security.Cryptography.SHA512]::HashData($stream))
		}
		finally {
			$stream.Dispose()
		}

		if ($integrity -cne $pin.Integrity) {
			throw "$($pin.Tarball) does not have the pinned integrity.`n  pinned: $($pin.Integrity)`n  actual: $integrity"
		}

		$entries = Read-Tarball $tarball
		$declared = ($utf8.GetString($entries['package/package.json']) | ConvertFrom-Json).license
		if ($declared -cne $pin.Licence) {
			throw "$($pin.Name) $($pin.Version) declares the licence '$declared', not '$($pin.Licence)'. Check it before the pin is changed."
		}

		if ($pin.Module) {
			$importer = $pin.Module
			$source = $utf8.GetString($entries["package/$($pin.Entry)"])
			$rewritten = $statement.Replace($source, [System.Text.RegularExpressions.MatchEvaluator] {
					param($match)
					$address = Resolve-Import $importer $match.Groups['name'].Value
					$match.Groups['lead'].Value + $match.Groups['quote'].Value + $address + $match.Groups['quote'].Value
				})
			if ($pin.Name -ceq '@codemirror/view') {
				if (-not $rewritten.Contains($cspNonceUpstream)) {
					throw "$($pin.Name) $($pin.Version) no longer has the cspNonce line that is patched. Check the patch before the pin is changed."
				}

				$rewritten = $rewritten.Replace($cspNonceUpstream, $cspNonceReplacement)
			}

			$output[$pin.Module] = [pscustomobject]@{ Bytes = $utf8.GetBytes($rewritten); Owner = "$($pin.Name)@$($pin.Version)" }
		}

		foreach ($member in $pin.Files.Keys) {
			if (-not $entries.ContainsKey("package/$member")) {
				throw "$($pin.Name) $($pin.Version) has no file '$member'."
			}

			$output[$pin.Files[$member]] = [pscustomobject]@{ Bytes = $entries["package/$member"]; Owner = "$($pin.Name)@$($pin.Version)" }
		}
	}

	$lines = [System.Collections.Generic.List[string]]::new()
	$lines.Add('# Written by scripts/pwsh/Sync-UiVendorAssets.ps1. Do not edit.')
	$lines.Add("# package`tname`tversion`tlicence`ttarball integrity")
	foreach ($pin in $pins) {
		$lines.Add("package`t$($pin.Name)`t$($pin.Version)`t$($pin.Licence)`t$($pin.Integrity)")
	}

	$lines.Add("# file`tpath`tSHA-256`tpackage")
	foreach ($path in $output.Keys) {
		$hash = [Convert]::ToHexString([System.Security.Cryptography.SHA256]::HashData([byte[]]$output[$path].Bytes)).ToLowerInvariant()
		$lines.Add("file`t$path`t$hash`t$($output[$path].Owner)")
	}

	# Everything was read and checked: only now is the destination replaced.
	foreach ($folder in 'codemirror', 'echarts') {
		$target = Join-Path $DestinationPath $folder
		if (Test-Path -LiteralPath $target) {
			Remove-Item -LiteralPath $target -Recurse -Force
		}
	}

	foreach ($path in $output.Keys) {
		$target = Join-Path $DestinationPath $path
		$null = New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force
		[System.IO.File]::WriteAllBytes($target, [byte[]]$output[$path].Bytes)
	}

	[System.IO.File]::WriteAllBytes((Join-Path $DestinationPath 'VENDORED_VERSIONS'), $utf8.GetBytes(($lines -join "`n") + "`n"))
	Write-Host "Wrote $($output.Count) files of $($pins.Count) packages to $DestinationPath."
}
finally {
	if ($downloads -and (Test-Path -LiteralPath $downloads)) {
		Remove-Item -LiteralPath $downloads -Recurse -Force
	}
}
