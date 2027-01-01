# Install and set up AgentDotNet

## Requirements

- The .NET SDK. The tool uses the MSBuild of the installed SDK.
- git. The tool reads the change from the git work tree and works only inside one.
- A solution (`.slnx` or `.sln`), a solution filter or a project file.
- For `test` and `verify`, the Microsoft.Testing.Platform runner selected in `global.json`.

## Install the tool

The tool is the `GoldBull.Apps.Cli.AgentDotNet` package and installs the command `agentdotnet`:

```bash
dotnet tool install --global GoldBull.Apps.Cli.AgentDotNet   # add --prerelease for a pre-release version
agentdotnet --version
```

The Claude Code hook and skill that `init` writes call `agentdotnet` by that name, so install it globally, or with
`--tool-path` into a folder on the `PATH`. A tool of a local manifest runs as `dotnet agentdotnet`, which they do not
find.

[Getting the packages](../getting-started.md#getting-the-packages) tells where packages are published and how to build
them from a clone. For packages you built yourself, add their folder as a NuGet source of the repository, so that the
restore finds the analyzer reference that `init` writes.

## Set up a repository

`init` adds the analyzer reference to the projects you name. Without `--project` it lists the projects of the solution,
changes nothing and ends with exit code 4:

```bash
agentdotnet init
agentdotnet init --project src/Orders/Orders.csproj --project src/Web/Web.csproj
```

The package gets the version of the tool. `init` writes `PrivateAssets="all"` on the reference. With central package
management the version goes to `Directory.Packages.props`. Running the same command again changes nothing.

| Option | Effect |
|--------|--------|
| `--project <path>` | A C# project that gets the reference; repeatable |
| `--annotations` | Also reference `GoldBull.AgentDotNet.Annotations`, which holds the attributes |
| `--claude-hooks` | Add a [Claude Code Stop hook](agent-instructions.md#the-claude-code-stop-hook) |
| `--claude-skill` | Write a [Claude Code skill](agent-instructions.md#the-claude-code-skill) |
| `--force` | Replace an existing skill that differs |

`--claude-hooks` and `--claude-skill` take effect only in a run that names at least one `--project`. The
[command reference](commands.md#init) lists the other options.

> [!IMPORTANT]
> `--annotations` also writes `PrivateAssets="all"`. In a library that you publish as a package and whose code uses the
> attributes, remove it from the annotations reference, so that the package declares the dependency.

Files outside the git work tree are refused. If one of the files cannot be changed, none is.

The analyzers report nothing about effects or ownership until code declares them. See [Analyzers](analyzers.md).

## First runs

Run these from the folder of the solution, or a folder below it:

```bash
agentdotnet check                    # build what the uncommitted changes reach
agentdotnet test --affected          # run the tests that they affect
agentdotnet impact OrderService      # what uses this type, and which tests reach it
```

To include committed work, name the commit your branch started from:

```bash
agentdotnet check --base "$(git merge-base HEAD main)"
```

## Run builds behind another program

`--prefix` puts a program in front of the `dotnet` commands of `restore`, `build` and `test`, for example a script that
queues builds on a shared machine, or a program that lowers their priority:

```bash
agentdotnet check --prefix=nice --prefix=-n --prefix=10 --max-parallelism 4
```

This runs `nice -n 10 dotnet build ...`. Write each argument as `--prefix=<argument>`, the program first. Give a program
that is not on the `PATH` by its full path.

The prefix does not cover what runs inside the tool: it evaluates the project files itself, and `impact` loads the
solution without it.

## Next

- Give your agent its [instructions](agent-instructions.md).
- Register the [MCP server](mcp.md) if your agent speaks MCP.
- For property and concurrency tests, see [`verify`](commands.md#verify).
