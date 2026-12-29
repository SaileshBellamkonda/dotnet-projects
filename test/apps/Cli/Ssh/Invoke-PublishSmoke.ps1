# ----------------------------------------------------------------------------------
# Copyright (c) 2026 Sailesh Bellamkonda.
# Licensed under the MIT License. See LICENSE file in the project root for full license information.
# ----------------------------------------------------------------------------------

<#
.SYNOPSIS
	Smoke run of the published SSH tool: every command once, against a server the tool itself hosts on a loopback port.

.DESCRIPTION
	CI runs this on the native publish for linux-x64 and win-x64. It generates keys, starts 'serve', records the host key with 'add-host', and runs 'sftp put',
	'sftp ls' and 'sftp get'. On Linux the server is stopped with SIGINT and has to exit 0; on Windows it is ended, because a script cannot send Ctrl+C to a child
	process alone.

	EXIT CODE
	0 when every command did what it should; an error otherwise.

.PARAMETER Tool
	The published executable.
#>
param(
	[Parameter(Mandatory)]
	[string] $Tool
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$tool = (Resolve-Path -LiteralPath $Tool).Path
$folder = Join-Path ([System.IO.Path]::GetTempPath()) "ssh-smoke-$([System.IO.Path]::GetRandomFileName())"
$null = New-Item -ItemType Directory -Path $folder, (Join-Path $folder 'files')
$passphrase = 'smoke-passphrase'
$server = $null

function Invoke-Tool {
	param([string[]] $Arguments, [string] $InputLine = '')

	$output = $InputLine | & $tool @Arguments
	if ($LASTEXITCODE -ne 0) {
		throw "'$($Arguments[0..1] -join ' ')' ended with $LASTEXITCODE."
	}

	return $output -join "`n"
}

Push-Location -LiteralPath $folder
try {
	# The host key is encrypted, so that 'serve' reads a passphrase too.
	$made = Invoke-Tool -Arguments 'keygen', '--out', 'host_key' -InputLine $passphrase
	$fingerprint = [regex]::Match($made, 'SHA256:[A-Za-z0-9+/]+').Value
	$null = Invoke-Tool -Arguments 'keygen', '--out', 'user_key', '--unencrypted'

	# The body of an RFC 4716 file is the blob in base64; header lines hold a colon or end a continued header.
	$continued = $false
	$blob = -join (Get-Content -LiteralPath 'user_key.pub' | Where-Object {
			$header = $continued -or $_.Contains(':') -or $_.StartsWith('----')
			$continued = $header -and $_.EndsWith('\')
			-not $header
		})

	Set-Content -LiteralPath 'alice.keys' -Value '{"format":"goldbull.authorized-keys","version":1}', "{`"user`":`"alice`",`"key`":`"$blob`"}"
	Set-Content -LiteralPath 'server.json' -Value '{ "listen": ["127.0.0.1"], "port": 0, "hostKeys": ["host_key"], "users": [ { "name": "alice", "authorizedKeys": "alice.keys", "sftpRoot": "files" } ] }'
	# Neither may be writable by others, whatever the umask.
	if (-not $IsWindows) {
		chmod 600 alice.keys server.json
	}

	Set-Content -LiteralPath 'passphrase' -Value $passphrase
	Set-Content -LiteralPath 'up' -Value 'smoke content'

	$server = Start-Process -FilePath $tool -ArgumentList 'serve', '--config', 'server.json' -PassThru -NoNewWindow `
		-RedirectStandardInput 'passphrase' -RedirectStandardOutput 'server.out' -RedirectStandardError 'server.err'
	# Keeps the handle, without which the exit code of the process is not readable later.
	$null = $server.Handle

	$port = $null
	$deadline = [datetime]::UtcNow.AddSeconds(30)
	while ($null -eq $port) {
		if ($server.HasExited -or [datetime]::UtcNow -gt $deadline) {
			throw "The server did not listen: $(Get-Content -Raw -LiteralPath 'server.err')"
		}

		Start-Sleep -Milliseconds 100
		$listening = Select-String -LiteralPath 'server.out' -Pattern 'listening on 127\.0\.0\.1:(\d+)' -ErrorAction SilentlyContinue
		if ($listening) {
			$port = $listening.Matches[0].Groups[1].Value
		}
	}

	$null = Invoke-Tool -Arguments 'add-host', "127.0.0.1:$port", '--fingerprint', $fingerprint, '--known-hosts', 'known_hosts'
	$destination = "alice@127.0.0.1:$port"
	$options = '--identity', 'user_key', '--known-hosts', 'known_hosts'
	$null = Invoke-Tool -Arguments (@('sftp', 'put', $destination, 'up', '/stored') + $options)
	$listed = Invoke-Tool -Arguments (@('sftp', 'ls', $destination, '/') + $options)
	if (-not $listed.Contains('stored')) {
		throw "The uploaded file is not listed: $listed"
	}

	$null = Invoke-Tool -Arguments (@('sftp', 'get', $destination, '/stored', 'down') + $options)
	if ((Get-FileHash -LiteralPath 'up').Hash -ne (Get-FileHash -LiteralPath 'down').Hash) {
		throw 'The downloaded file differs from the uploaded one.'
	}

	if (-not $IsWindows) {
		/bin/kill -INT $server.Id
		if (-not $server.WaitForExit(30000) -or $server.ExitCode -ne 0) {
			throw "The server did not stop cleanly on SIGINT: $(Get-Content -Raw -LiteralPath 'server.err')"
		}
	}

	Write-Host 'Every command of the published tool worked.'
}
finally {
	if ($server -and -not $server.HasExited) {
		$server.Kill()
		$server.WaitForExit()
	}

	Pop-Location
	Remove-Item -LiteralPath $folder -Recurse -Force
}
