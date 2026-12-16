# Contributing

The contributor documentation is in [docs/README.md](docs/README.md#contributor-documentation). Before the first change, read:

1. [Architecture](docs/dev/architecture.md): where code belongs and which dependencies are allowed.
2. [Code standards](docs/dev/code-standards.md): naming, patterns and testing.
3. [Development process](docs/dev/development-process.md): building, testing, commits and committed content.

Changing documentation? See [Documentation](docs/dev/documentation.md).

## Prerequisites

| Tool | Needed for |
|---|---|
| The .NET SDK that [`global.json`](global.json) pins | everything |
| PowerShell 7 (`pwsh`) on the `PATH` | `Release` builds, packing and the scripts under `scripts/pwsh/` |
| Docker | the [Docker-backed test tiers](docs/dev/development-process.md#docker-backed-test-tiers); without an engine those tests skip |
| Chrome | the browser tests |
| SAP NCo 3.1 (optional) | `Sap.NCo` only: see [`build/ref/`](build/ref/README.md) |

## First build

```bash
dotnet build dotnet-projects.linux.slnf                # on Windows: dotnet-projects.windows-ci.slnf
pwsh scripts/pwsh/Invoke-Tests.ps1                     # unit tests: no Docker, no browser
pwsh scripts/pwsh/Invoke-Tests.ps1 -Tier Integration   # needs Docker
```

Without the SAP NCo binaries a build of the whole solution fails, as does one of `dotnet-projects.windows.slnf`, the
Windows filter that holds `Sap.NCo`. The Linux and macOS filter also leaves out the Windows-only projects and the
native-AOT smoke hosts. What each tier of the script runs
is under [Testing Commands](docs/dev/development-process.md#testing-commands).

Commit messages follow [Conventional Commits](https://www.conventionalcommits.org/): `<type>(<scope>): <summary>`, with
the project or product as the scope.
