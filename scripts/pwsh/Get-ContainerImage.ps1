# ----------------------------------------------------------------------------------
# Copyright (c) 2026 Sailesh Bellamkonda.
# Licensed under the MIT License. See LICENSE file in the project root for full license information.
# ----------------------------------------------------------------------------------

<#
.SYNOPSIS
	Pulls container images before the tests that need them, retrying a registry that limits or times out.

.DESCRIPTION
	A registry can answer a pull with 'toomanyrequests' or not answer at all for a moment. containerlab and Berth pull once, so a lab fails to deploy or a test
	fails with 'No such image'. A CI job that needs an image runs this script first: it pulls each image with `docker pull`, waits between attempts (the delay doubles up
	to two minutes, with jitter), and leaves the image in the engine's store, where containerlab and Berth find it.

	NAMES
	-Name takes the names of the table $imageSources below. The table holds no tag: a name lists the source files that declare the image, and the reference is read from
	them, so a tag is changed in the code alone. It fails when a file does not hold exactly one reference of the repository or when two files of one name differ.

	NOT RETRIED
	An answer that a later attempt cannot change: access denied, authentication required, an unknown repository, tag or manifest, a malformed reference.

	EXIT CODE
	0 when every image was pulled; 1 otherwise.

.PARAMETER Name
	Names of images of the table.

.PARAMETER Image
	Image references to pull as they are, for one that a variable of the workflow can replace.

.PARAMETER Attempts
	The most pulls of one image.

.PARAMETER DelaySeconds
	The wait after the first failed pull.

.PARAMETER SelfTest
	Run the checks of the script itself (every name of the table resolves against the repository; the retries, against a stand-in for docker) and exit 0 when they all hold.

.EXAMPLE
	./scripts/pwsh/Get-ContainerImage.ps1 -Name Postgres, ClabHelper

.EXAMPLE
	./scripts/pwsh/Get-ContainerImage.ps1 -SelfTest
#>
[CmdletBinding()]
param(
	[string[]] $Name = @(),
	[string[]] $Image = @(),
	[ValidateRange(1, 20)]
	[int] $Attempts = 5,
	[ValidateRange(0, 600)]
	[int] $DelaySeconds = 15,
	[switch] $SelfTest
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repositoryRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))

$workflowLabs = 'test/nettiller/Integration/Workflow'
$dtfxLabs = 'test/nettiller/Integration/DTFx'
$routerLabs = 'test/nettiller/Integration/Standalone/Live/RouterLabs.cs'
$vendorLabs = @("$workflowLabs/ContainerLab/Fixtures/ClabLabs.Vendors.cs", "$dtfxLabs/ContainerLab/Fixtures/ClabLabs.Vendors.cs", $routerLabs)
$openSshLabs = @("$workflowLabs/ContainerLab/Fixtures/ClabLabs.cs", "$dtfxLabs/ContainerLab/Fixtures/ClabLabs.cs")

$imageSources = [ordered]@{
	Alpine          = @{
		Repository = 'alpine'
		Files      = @(
			"$workflowLabs/ContainerLab/Fixtures/ClabLabs.cs"
			"$dtfxLabs/ContainerLab/Fixtures/ClabLabs.cs"
			"$workflowLabs/Fixtures/Kernel/KernelLabFixture.cs"
			"$dtfxLabs/Fixtures/Kernel/KernelLabFixture.cs"
			'test/nettiller/Integration/Standalone/Fixtures/TelnetLabImage.cs')
	}
	AlpineContainerStep = @{ Repository = 'alpine'; Files = @('test/workflow/Steps/Container/ContainerDockerTests.cs') }
	AlpineLatest    = @{ Repository = 'alpine'; Files = @('test/foundation/ContainerLab/Fixtures/ContainerLabFixture.cs') }
	Azurite         = @{ Repository = 'mcr.microsoft.com/azure-storage/azurite'; Files = @('test/workflow/Steps/Emulators/AzuriteEmulator.cs') }
	ClabHelper      = @{ Repository = 'ghcr.io/srl-labs/clab'; Files = @('src/foundation/ContainerLab/Runner/ContainerLabHostOptions.cs') }
	ElasticMq       = @{ Repository = 'softwaremill/elasticmq-native'; Files = @('test/workflow/Steps/Sqs/ElasticMqFixture.cs') }
	Frr             = @{ Repository = 'quay.io/frrouting/frr'; Files = $vendorLabs }
	Kafka           = @{ Repository = 'apache/kafka'; Files = @('test/workflow/Steps/Kafka/KafkaBrokerFixture.cs') }
	LdapServer      = @{ Repository = 'mcr.microsoft.com/dotnet/sdk'; Files = @('test/workflow/Steps/Ldap/Dockerfile') }
	OpenSsh         = @{ Repository = 'lscr.io/linuxserver/openssh-server'; Files = @('test/nettiller/TestKit/Fixtures/SshTargetFixture.cs') + $openSshLabs }
	# The SSH interoperability tests pin the digest too.
	OpenSshInterop  = @{ Repository = 'lscr.io/linuxserver/openssh-server'; Files = @('test/ssh/Interop/OpenSsh/OpenSshServerFixture.cs') }
	Postgres        = @{
		Repository = 'postgres'
		Files      = @(
			'test/apps/Cli/Database/DatabaseServerFixture.cs'
			'test/foundation/Connections/PostgreSQL/TokenStoreDatabaseFixture.cs'
			'test/foundation/PostgreSQL/PostgreSqlContainerFixture.cs'
			'test/logmgmt/PostgreSQL/LogMgmtPostgreSqlContainerFixture.cs'
			'test/nettiller/Leasing/PostgreSQL/NetTillerPostgreSqlContainerFixture.cs'
			'test/nettiller/Management/Archive/PostgreSQL/NetTillerPostgreSqlContainerFixture.cs'
			"$workflowLabs/Fixtures/NetTillerPostgreSqlFixture.cs"
			"$dtfxLabs/Fixtures/PostgresFixture.cs"
			'test/opsrotaplus/PostgreSQL/OpsRotaPlusPostgreSqlContainerFixture.cs'
			'test/samples/DTFx/Agents/Test/PostgreSqlFixture.cs'
			'test/workflow/Store/PostgreSQL/PostgreSqlContainerFixture.cs'
			'samples/Web/WorkflowDemo/DemoPostgreSql.cs')
	}
	PowerShellSsh   = @{ Repository = 'mcr.microsoft.com/dotnet/sdk'; Files = @('test/workflow/Steps/PowerShell/Dockerfile') }
	RabbitMq        = @{ Repository = 'rabbitmq'; Files = @('test/workflow/Steps/RabbitMq/RabbitMqBrokerFixture.cs') }
	SeaweedFs       = @{ Repository = 'chrislusf/seaweedfs'; Files = @('test/workflow/Steps/Emulators/SeaweedFsEmulator.cs') }
	ServiceBusEmulator = @{ Repository = 'mcr.microsoft.com/azure-messaging/servicebus-emulator'; Files = @('test/workflow/Steps/ServiceBus/ServiceBusEmulatorFixture.cs') }
	# The SQL Server that the emulator stores its data in; the Berth module declares it.
	ServiceBusSql   = @{ Repository = 'mcr.microsoft.com/mssql/server'; Files = @('src/berth/Modules/ServiceBus/ServiceBusBuilder.cs') }
	SrLinux         = @{ Repository = 'ghcr.io/nokia/srlinux'; Files = $vendorLabs }
}

# The one reference of a repository that a source file holds, as a tag, a digest or both.
function Get-SourceReference([string] $root, [string] $file, [string] $repository) {
	$path = Join-Path $root $file
	if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
		throw "$file does not exist; update `$imageSources."
	}

	# A reference starts after a quote, white space or the start of a line, so that 'alpine' does not match inside another repository.
	$pattern = '(?m)(?<=^|["\s])' + [regex]::Escape($repository) + '(?::[A-Za-z0-9_][A-Za-z0-9_.-]*(?:@sha256:[0-9a-f]{64})?|@sha256:[0-9a-f]{64})(?=["\s]|$)'
	$found = @([regex]::Matches([System.IO.File]::ReadAllText($path), $pattern) | ForEach-Object Value | Sort-Object -Unique -CaseSensitive)
	if ($found.Count -ne 1) {
		throw "$file holds $($found.Count) references of $repository ($($found -join ', ')); exactly one is expected."
	}

	return $found[0]
}

function Resolve-ImageName([string] $imageName) {
	if (-not $imageSources.Contains($imageName)) {
		throw "Unknown image name '$imageName'. Known: $($imageSources.Keys -join ', ')."
	}

	$source = $imageSources[$imageName]
	$references = @($source.Files | ForEach-Object { Get-SourceReference $repositoryRoot $_ $source.Repository } | Sort-Object -Unique -CaseSensitive)
	if ($references.Count -ne 1) {
		throw "The sources of '$imageName' differ: $($references -join ', ')."
	}

	return $references[0]
}

# Pulls one reference. $pull runs one attempt and returns its exit code and output; $wait sleeps.
function Invoke-Pull([string] $reference, [scriptblock] $pull, [scriptblock] $wait) {
	for ($attempt = 1; $attempt -le $Attempts; $attempt++) {
		Write-Host "docker pull $reference (attempt $attempt of $Attempts)"
		$result = & $pull $reference
		Write-Host ($result.Output -join [Environment]::NewLine)
		if ($result.ExitCode -eq 0) {
			return $true
		}

		$text = $result.Output -join ' '
		if ($text -notmatch 'toomanyrequests' -and $text -match 'denied|unauthorized|authentication required|manifest unknown|repository does not exist|: not found|invalid reference format') {
			Write-Host "The pull of $reference cannot succeed; not retried."
			return $false
		}

		if ($attempt -lt $Attempts) {
			$delay = [Math]::Min(120.0, $DelaySeconds * [Math]::Pow(2, $attempt - 1))
			# Jitter: jobs that were limited together must not come back together.
			$delay = [int] ($delay * (1 + (Get-Random -Minimum 0.0 -Maximum 0.5)))
			Write-Host "Retrying in $delay s."
			& $wait $delay
		}
	}

	Write-Host "The pull of $reference failed $Attempts times."
	return $false
}

$dockerPull = {
	param($reference)
	$output = @(& docker pull $reference 2>&1 | ForEach-Object { "$_" })
	@{ ExitCode = $LASTEXITCODE; Output = $output }
}
$sleep = { param($seconds) Start-Sleep -Seconds $seconds }

function Invoke-SelfTest {
	$failures = [System.Collections.Generic.List[string]]::new()
	function Test-That([string] $what, [bool] $holds) {
		if (-not $holds) { $failures.Add($what) }
	}

	foreach ($imageName in $imageSources.Keys) {
		try { Write-Host "$imageName = $(Resolve-ImageName $imageName)" }
		catch { $failures.Add("$imageName does not resolve: $($_.Exception.Message)") }
	}

	# Runs Invoke-Pull against a stand-in that fails with the given message the given number of times.
	function Test-Pull([string] $message, [int] $failing) {
		$state = @{ Calls = 0; Waits = [System.Collections.Generic.List[int]]::new() }
		$pull = {
			param($reference)
			$state.Calls++
			if ($state.Calls -le $failing) { @{ ExitCode = 1; Output = @($message) } } else { @{ ExitCode = 0; Output = @('done') } }
		}.GetNewClosure()
		$wait = { param($seconds) $state.Waits.Add($seconds) }.GetNewClosure()
		$state.Pulled = Invoke-Pull 'example.com/image:1' $pull $wait
		return $state
	}

	$limited = Test-Pull 'toomanyrequests: retry-after: 471us, allowed: 44000/minute' 2
	Test-That 'a limited pull is retried until it succeeds' ($limited.Pulled -and $limited.Calls -eq 3 -and $limited.Waits.Count -eq 2)
	Test-That 'the wait grows' ($limited.Waits[0] -ge $DelaySeconds -and $limited.Waits[1] -ge 2 * $DelaySeconds)

	$down = Test-Pull 'Get "https://lscr.io/v2/": context deadline exceeded' 1000
	Test-That 'the retries are bounded' (-not $down.Pulled -and $down.Calls -eq $Attempts -and $down.Waits.Count -eq $Attempts - 1)

	foreach ($message in 'error from registry: denied', 'manifest for example.com/image:1 not found: manifest unknown', 'pull access denied, repository does not exist') {
		$refused = Test-Pull $message 1000
		Test-That "'$message' is not retried" (-not $refused.Pulled -and $refused.Calls -eq 1)
	}

	$temporary = Join-Path ([System.IO.Path]::GetTempPath()) "container-image-$([Guid]::NewGuid().ToString('N'))"
	$null = New-Item -ItemType Directory -Path $temporary
	try {
		Set-Content -LiteralPath (Join-Path $temporary 'one.cs') -Value 'a = "alpine:3.20"; b = "quay.io/x/alpine:1";'
		Set-Content -LiteralPath (Join-Path $temporary 'two.cs') -Value 'a = "alpine:3.20"; b = "alpine:latest";'
		Test-That 'a reference is read from a source' ((Get-SourceReference $temporary 'one.cs' 'alpine') -ceq 'alpine:3.20')
		foreach ($file in 'two.cs', 'missing.cs') {
			$threw = $false
			try { $null = Get-SourceReference $temporary $file 'alpine' } catch { $threw = $true }
			Test-That "$file is refused" $threw
		}
	}
	finally {
		Remove-Item -LiteralPath $temporary -Recurse -Force
	}

	if ($failures.Count -gt 0) {
		$failures | ForEach-Object { Write-Host "FAILED: $_" }
		return 1
	}

	Write-Host 'Self-test passed.'
	return 0
}

if ($SelfTest) {
	exit (Invoke-SelfTest)
}

if ($Name.Count -eq 0 -and $Image.Count -eq 0) {
	throw 'Give -Name or -Image.'
}

# Resolve every name before the first pull, so a wrong name fails at once.
$references = @($Name | ForEach-Object { Resolve-ImageName $_ }) + $Image
$failed = @($references | Where-Object { -not (Invoke-Pull $_ $dockerPull $sleep) })
if ($failed.Count -gt 0) {
	Write-Host "Not pulled: $($failed -join ', ')"
	exit 1
}

exit 0
