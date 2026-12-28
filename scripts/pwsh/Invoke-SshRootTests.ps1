# ----------------------------------------------------------------------------------
# Copyright (c) 2026 Sailesh Bellamkonda.
# Licensed under the MIT License. See LICENSE file in the project root for full license information.
# ----------------------------------------------------------------------------------

<#
.SYNOPSIS
	Runs the SSH tests that need root (trait Category=Root) as root in a throwaway Linux container. A skipped test is a failure.

.DESCRIPTION
	The repository is mounted read-only, copied inside the container, published there and run there, so nothing on the host changes and no file is written into the
	working tree. The container gets clang and the zlib headers (for Native AOT) and restores packages itself, so it needs the network. DOTNET_PROCESSOR_COUNT is handed
	on to the container when it is set.

	For each test project:
	- Projects in its Probe/ folder are programs the tests start: each is published native into probe-aot and for the runtime into probe-jit, beside the tests.
	- Programs outside that folder that its tests start are named in its aot-probes.txt, one project a line: each is published native into probe-aot.
	- A container-setup.sh in its folder runs as root before the tests (accounts, PAM service files).
	- The tests run with --filter-trait Category=Root --fail-skips on --minimum-expected-tests 1.
	- A project with a Domain/ folder has tests of the trait Category=Domain too, which need the domain that Domain/container-setup.sh makes. They run after
	the tests of every project, so that the others run on a system without a domain.

	EXIT CODE
	0 when every project ran at least one test and none failed or was skipped.

.PARAMETER Project
	Test project files, relative to the repository root. Default: every project under test/ssh and test/apps/Cli/Ssh with a test of the trait Category=Root.

.PARAMETER Filter
	A test class filter (--filter-class), for example *IdentityDrop*.

.PARAMETER Image
	The SDK image. Default: mcr.microsoft.com/dotnet/sdk with the version of global.json.

.PARAMETER Docker
	The docker command. Default: the environment variable DOCKER, else docker from PATH.

.EXAMPLE
	./scripts/pwsh/Invoke-SshRootTests.ps1
#>

[CmdletBinding()]
param(
	[string[]]$Project,
	[string]$Filter,
	[string]$Image,
	[string]$Docker = $(if ($env:DOCKER) { $env:DOCKER } else { 'docker' })
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path

if (-not $Project) {
	$Project = @(
		Get-ChildItem (Join-Path $root 'test/ssh'), (Join-Path $root 'test/apps/Cli/Ssh') -Recurse -Filter '*.Tests.csproj' | Where-Object {
			Get-ChildItem $_.DirectoryName -Recurse -Filter '*.cs' |
				Where-Object FullName -NotMatch '[\\/](bin|obj)[\\/]' |
				Select-String -SimpleMatch 'Trait("Category", "Root")' -List
		} | ForEach-Object { [IO.Path]::GetRelativePath($root, $_.FullName).Replace('\', '/') }
	)

	# A filtered run leaves out the projects that name no such class with a root test: each project that runs has to run a test. A folder
	# with a project of its own belongs to that project alone.
	if ($Filter) {
		$Project = @($Project | Where-Object {
			$directory = Split-Path (Join-Path $root $_) -Parent
			$nested = @(Get-ChildItem $directory -Recurse -Filter '*.csproj' | ForEach-Object { $_.DirectoryName + [IO.Path]::DirectorySeparatorChar } |
					Where-Object { $_ -ne $directory + [IO.Path]::DirectorySeparatorChar })
			Get-ChildItem $directory -Recurse -Filter '*.cs' | Where-Object {
				$file = $_.FullName
				$_.BaseName -like $Filter -and -not ($nested | Where-Object { $file.StartsWith($_) }) -and
					(Select-String -Path $file -SimpleMatch 'Trait("Category", "Root")' -Quiet)
			}
		})
	}
}

if (-not $Project) {
	throw 'No test project of the SSH libraries or tool has a test of the trait Category=Root.'
}

if (-not $Image) {
	$version = (Get-Content (Join-Path $root 'global.json') -Raw | ConvertFrom-Json).sdk.version
	$Image = "mcr.microsoft.com/dotnet/sdk:$version-noble"
}

$inside = @'
set -eu
filter="$1"
shift

# Says whether the filter names a test class with a root test below a folder; "in" for its Domain folder, "out" for the rest.
names() {
	[ -n "$filter" ] || return 0
	if [ "$2" = in ]; then
		found="$(find "$1/Domain" -name '*.cs')"
	else
		found="$(find "$1" -name '*.cs' -not -path "$1/Domain/*" -not -path "$1/bin/*" -not -path "$1/obj/*")"
	fi
	for file in $found; do
		class="$(basename "$file" .cs)"
		case "$class" in
			$filter) ! grep -qF 'Trait("Category", "Root")' "$file" || return 0 ;;
		esac
	done
	return 1
}

run() {
	set -- "$@" --fail-skips on --minimum-expected-tests 1 --output Detailed
	[ -z "$filter" ] || set -- "$@" --filter-class "$filter"
	dotnet "$@" || failed=1
}

apt-get update -qq >/dev/null
apt-get install -y -qq --no-install-recommends clang zlib1g-dev >/dev/null
mkdir /work
cd /src
tar --exclude=bin --exclude=obj --exclude=./.git --exclude=./.claude --exclude=./.coderag --exclude=./.mcp.json --exclude='.env*' --exclude=./artifacts -cf - . | tar -xf - -C /work
cd /work
rid="linux-$(dpkg --print-architecture | sed 's/amd64/x64/')"
failed=0
domain=""
for project; do
	directory="$(dirname "$project")"
	out="/out/$(basename "$project" .csproj)"
	dotnet publish "$project" -c ReleaseLocal -f net10.0 -o "$out" -tl:off -v quiet -p:EnableSourceControlManagerQueries=false -p:EnableSourceLink=false
	for probe in "$directory"/Probe/*.csproj; do
		[ -e "$probe" ] || continue
		dotnet publish "$probe" -c ReleaseLocal -f net10.0 -r "$rid" -o "$out/probe-aot" -tl:off -v quiet -p:EnableSourceControlManagerQueries=false -p:EnableSourceLink=false
		dotnet publish "$probe" -c ReleaseLocal -f net10.0 -p:PublishAot=false -o "$out/probe-jit" -tl:off -v quiet -p:EnableSourceControlManagerQueries=false -p:EnableSourceLink=false
	done
	if [ -f "$directory/aot-probes.txt" ]; then
		for probe in $(sed 's/\r$//; /^#/d' "$directory/aot-probes.txt"); do
			dotnet publish "$probe" -c ReleaseLocal -f net10.0 -r "$rid" -o "$out/probe-aot" -tl:off -v quiet -p:EnableSourceControlManagerQueries=false -p:EnableSourceLink=false
		done
	fi
	# The tests start programs as other accounts.
	chmod -R a+rX /out
	if [ -f "$directory/container-setup.sh" ]; then
		sed 's/\r$//' "$directory/container-setup.sh" | sh
	fi
	alone=""
	if [ -d "$directory/Domain" ] && names "$directory" in; then
		domain="$domain $project"
		# A filter that names classes of the domain alone leaves the other pass without a test.
		names "$directory" out || alone=yes
	fi
	if [ -z "$alone" ]; then
		run "$out"/*.Tests.dll --filter-trait Category=Root --filter-not-trait Category=Domain
	fi
done
for project in $domain; do
	directory="$(dirname "$project")"
	sed 's/\r$//' "$directory/Domain/container-setup.sh" | sh
	run "/out/$(basename "$project" .csproj)"/*.Tests.dll --filter-trait Category=Domain
done
exit $failed
'@ -replace "`r", ''

# SYS_PTRACE: the tests look at the descriptors of processes that are not dumpable.
# The sysctl: a container takes every port for unprivileged, where a system keeps those below 1024 for root.
$arguments = @('run', '--rm', '--cap-add', 'SYS_PTRACE', '--sysctl', 'net.ipv4.ip_unprivileged_port_start=1024', '--name', "ssh-trial-root-$([guid]::NewGuid().ToString('N').Substring(0, 8))", '--volume', "${root}:/src:ro")

if ($env:DOTNET_PROCESSOR_COUNT) {
	$arguments += @('--env', "DOTNET_PROCESSOR_COUNT=$env:DOTNET_PROCESSOR_COUNT")
}

$arguments += @('--env', 'DOTNET_CLI_TELEMETRY_OPTOUT=1', $Image, 'bash', '-c', $inside, 'bash', $Filter) + $Project

& $Docker @arguments
exit $LASTEXITCODE
