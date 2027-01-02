# ----------------------------------------------------------------------------------
# Copyright (c) 2026 Sailesh Bellamkonda.
# Licensed under the MIT License. See LICENSE file in the project root for full license information.
# ----------------------------------------------------------------------------------

# The fixed wrapper of the PowerShell step. It reads one JSON object from standard input and reports in one line.
# Values are data: they are splatted into the script file. No text of the input becomes code.

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$console = [Console]::Out
$reader = [System.IO.StreamReader]::new([Console]::OpenStandardInput(), [System.Text.UTF8Encoding]::new($false))
$documentOptions = [System.Text.Json.JsonDocumentOptions]::new()
$documentOptions.MaxDepth = 64
$request = [System.Text.Json.JsonDocument]::Parse($reader.ReadToEnd(), $documentOptions).RootElement

# What a script writes to the console goes nowhere, so that it cannot pose as the report.
[Console]::SetOut([System.IO.TextWriter]::Null)

# Not ConvertFrom-Json, which turns text that looks like a date into a date.
function ConvertFrom-Element([System.Text.Json.JsonElement]$Element) {
	switch ($Element.ValueKind.ToString()) {
		'Object' {
			$table = @{}
			foreach ($property in $Element.EnumerateObject()) { $table[$property.Name] = ConvertFrom-Element $property.Value }
			return $table
		}
		'Array' {
			$items = [object[]]::new($Element.GetArrayLength())
			$index = 0
			foreach ($item in $Element.EnumerateArray()) { $items[$index++] = ConvertFrom-Element $item }
			return , $items
		}
		'String' { return $Element.GetString() }
		'Number' {
			$integer = 0
			if ($Element.TryGetInt32([ref]$integer)) { return $integer }
			$long = 0L
			if ($Element.TryGetInt64([ref]$long)) { return $long }
			return $Element.GetDouble()
		}
		'True' { return $true }
		'False' { return $false }
		default { return $null }
	}
}

# Runs here, or on the target of a session.
$runner = {
	param($Path, $Parameters, [int]$Limit, $IdempotencyKey)

	$ErrorActionPreference = 'Continue'
	$ProgressPreference = 'SilentlyContinue'
	if ($IdempotencyKey) { $env:GB_IDEMPOTENCY_KEY = $IdempotencyKey }

	$output = [System.Text.StringBuilder]::new()
	$errors = [System.Text.StringBuilder]::new()
	$state = @{ OutputCut = $false; ErrorsCut = $false; Failed = $false; ExitCode = 0 }
	$add = {
		param([System.Text.StringBuilder]$Builder, [string]$Text, [string]$Cut)
		$room = $Limit - $Builder.Length
		if ($Text.Length + 1 -le $room) {
			$null = $Builder.Append($Text).Append("`n")
		}
		else {
			if ($room -gt 0) { $null = $Builder.Append($Text.Substring(0, [Math]::Min($room, $Text.Length))) }
			$state[$Cut] = $true
		}
	}

	$global:LASTEXITCODE = 0
	try {
		& { & $Path @Parameters } *>&1 | ForEach-Object {
			if ($_ -is [System.Management.Automation.ErrorRecord]) {
				# A native program writes progress to its error stream, which is no error of the script.
				if ($_.FullyQualifiedErrorId -notlike 'NativeCommandError*') { $state.Failed = $true }
				& $add $errors ([string]$_) 'ErrorsCut'
			}
			else {
				$_
			}
		} | Out-String -Stream -Width 32766 | ForEach-Object { & $add $output $_ 'OutputCut' }
		if ($null -ne $global:LASTEXITCODE) { $state.ExitCode = [int]$global:LASTEXITCODE }
	}
	catch {
		$state.Failed = $true
		$state.ExitCode = 1
		& $add $errors ([string]$_) 'ErrorsCut'
	}

	[pscustomobject]@{
		Output    = $output.ToString().TrimEnd("`r", "`n")
		Errors    = $errors.ToString().TrimEnd("`r", "`n")
		ExitCode  = $state.ExitCode
		OutputCut = $state.OutputCut
		ErrorsCut = $state.ErrorsCut
		Failed    = $state.Failed
	}
}

function Write-Report([string]$Status, $Result) {
	$utf8 = [System.Text.UTF8Encoding]::new($false)
	$fields = @(
		$request.GetProperty('marker').GetString()
		$Status
		[string][int]$Result.ExitCode
		[string][int][bool]$Result.OutputCut
		[string][int][bool]$Result.ErrorsCut
		[string][int][bool]$Result.Failed
		[Convert]::ToBase64String($utf8.GetBytes([string]$Result.Output))
		[Convert]::ToBase64String($utf8.GetBytes([string]$Result.Errors))
		'end'
	)
	$console.WriteLine()
	$console.WriteLine($fields -join '|')
	$console.Flush()
}

function Get-Text([System.Text.Json.JsonElement]$Element, [string]$Name) {
	return $Element.GetProperty($Name).GetString()
}

$stage = 'connect'
$session = $null
$folder = $null
$heard = $null
$limit = 1024
try {
	$limit = $request.GetProperty('limit').GetInt32()
	$script = $null
	$parameters = @{}
	$key = $null
	$element = [System.Text.Json.JsonElement]::new()
	if ($request.TryGetProperty('script', [ref]$element)) {
		$script = $element.GetString()
		$parameters = ConvertFrom-Element $request.GetProperty('parameters')
		$key = Get-Text $request 'idempotencyKey'
	}

	$target = [System.Text.Json.JsonElement]::new()
	if (-not $request.TryGetProperty('target', [ref]$target)) {
		$stage = 'remote'
		Write-Report 'ok' (& $runner $script $parameters $limit $key)
		return
	}

	$connect = @{ ErrorAction = 'Stop'; Port = $target.GetProperty('port').GetInt32() }
	if ((Get-Text $target 'type') -eq 'pssh') {
		if ($PSVersionTable.PSVersion -lt [version]'7.3') {
			Write-Report 'version' $null
			return
		}

		$knownHosts = Get-Text $target 'knownHostsFile'
		$connect.HostName = Get-Text $target 'host'
		$connect.UserName = Get-Text $target 'userName'
		$connect.KeyFilePath = Get-Text $target 'keyFile'
		$connect.ConnectingTimeout = 30000
		# The options on the command line of ssh win over every configuration file.
		$connect.Options = @{
			StrictHostKeyChecking  = 'yes'
			UserKnownHostsFile     = $knownHosts
			GlobalKnownHostsFile   = $knownHosts
			UpdateHostKeys         = 'no'
			BatchMode              = 'yes'
			PasswordAuthentication = 'no'
			IdentitiesOnly         = 'yes'
		}
	}
	else {
		$password = [System.Security.SecureString]::new()
		foreach ($character in (Get-Text $target 'password').ToCharArray()) { $password.AppendChar($character) }
		$connect.ComputerName = Get-Text $target 'host'
		$connect.Credential = [System.Management.Automation.PSCredential]::new((Get-Text $target 'userName'), $password)
		$connect.UseSSL = $target.GetProperty('useSsl').GetBoolean()
	}

	# pwsh writes what ssh says to the console and leaves it out of the exception, so the connect is listened to.
	$heard = [System.IO.StringWriter]::new()
	[Console]::SetOut($heard)
	$session = New-PSSession @connect
	[Console]::SetOut([System.IO.TextWriter]::Null)
	$stage = 'remote'
	if ($null -eq $script) {
		Write-Report 'ok' $null
		return
	}

	# The script is copied, so that its parameters can be splatted into the file and no text becomes a script block.
	$folder = Invoke-Command -Session $session -ErrorAction Stop -ScriptBlock {
		$path = Join-Path ([System.IO.Path]::GetTempPath()) ('gb-pwsh-' + [guid]::NewGuid().ToString('N'))
		# Windows PowerShell has no $IsWindows. Its temporary folder is the account's own.
		if ($PSVersionTable.PSEdition -eq 'Desktop' -or $IsWindows) {
			$null = New-Item -ItemType Directory -Path $path
		}
		else {
			# Created with its mode, whatever the umask of the account is.
			$null = & mkdir -m 700 -- $path
			if ($LASTEXITCODE -ne 0) { throw 'The folder for the script could not be created.' }
		}

		$path
	}
	$remote = Invoke-Command -Session $session -ErrorAction Stop -ArgumentList $folder, ([System.IO.Path]::GetFileName($script)) -ScriptBlock {
		param($Folder, $Name)
		Join-Path $Folder $Name
	}
	Copy-Item -LiteralPath $script -Destination $remote -ToSession $session -ErrorAction Stop
	Write-Report 'ok' (Invoke-Command -Session $session -ErrorAction Stop -ScriptBlock $runner -ArgumentList $remote, $parameters, $limit, $key)
}
catch {
	$text = [string]$_
	$status = $stage
	if ($stage -eq 'connect') {
		if ($null -ne $heard) {
			# The lines of ssh can arrive just after the exception.
			Start-Sleep -Milliseconds 500
			$text += "`n" + $heard.ToString()
		}

		if ($text -match 'Host key verification failed') { $status = 'hostkey' }
		elseif ($text -match 'Permission denied|Access is denied|user name or password') { $status = 'auth' }
	}

	# Cut after the match, so that the report stays within what the step reads.
	if ($text.Length -gt $limit) { $text = $text.Substring(0, $limit) }

	Write-Report $status ([pscustomobject]@{ ExitCode = 1; Failed = $true; Errors = $text })
}
finally {
	if ($null -ne $session) {
		if ($null -ne $folder) {
			Invoke-Command -Session $session -ErrorAction SilentlyContinue -ArgumentList $folder -ScriptBlock {
				param($Folder)
				Remove-Item -LiteralPath $Folder -Recurse -Force -ErrorAction SilentlyContinue
			}
		}

		Remove-PSSession -Session $session -ErrorAction SilentlyContinue
	}
}
