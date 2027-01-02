# GoldBull.Apps.Cli.AgentDotNet

The `agentdotnet` .NET tool, which gives AI coding agents and developers compact build and test feedback on a C# solution.

The tool is in development. It needs the .NET SDK and git. The
[AgentDotNet guide](https://saileshbellamkonda.github.io/dotnet-projects/agentdotnet/index.html) has the set-up and the
command reference. The commands:

```text
agentdotnet check [SOLUTION] [--base <ref>] [--json]
agentdotnet test --affected [SOLUTION] [--base <ref>] [--json] [--list]
agentdotnet test --project <name> [SOLUTION] [--class <Namespace.Class>]
agentdotnet verify [SOLUTION] [--base <ref>] [--project <csproj>] [--test <name>] [--seed <seed>] [--trace <file>] [--api <ref>] [--mutants] [--json]
agentdotnet impact <symbol> [SOLUTION] [--id <id>] [--json]
agentdotnet rename <symbol> <new-name> [SOLUTION] [--apply] [--preview-id <id>] [--json]
agentdotnet change-signature <symbol> <parameters> [SOLUTION] [--apply] [--preview-id <id>] [--json]
agentdotnet mcp [SOLUTION]
agentdotnet init [SOLUTION] --project <csproj> [--annotations] [--claude-hooks] [--claude-skill] [--force]
agentdotnet hook stop [SOLUTION]
```

`check` builds the projects that the change reaches and reports their diagnostics. Without `--base` the change is what
is not committed yet. Without a solution it takes the only one of the current folder or of a folder above it.

| Option | Meaning |
|--------|---------|
| `--base <ref>` | Also check what changed since this commit, branch or tag |
| `--json` | Write the result as JSON |
| `--max-diagnostics <count>` | How many groups of diagnostics to report (20) |
| `--prefix=<argument>` | Run the build behind a program; repeat for the program and each argument |
| `--max-parallelism <count>` | How many processors the build may use |
| `-c`, `--configuration <name>` | The build configuration (`Debug`) |
| `--directory <path>` | The folder to check from |
| `--state-folder <path>` | Where the build records are kept between runs |

`test --affected` restores the solution, selects the test projects that the change reaches, builds them and runs them
with `dotnet test`, which needs the Microsoft.Testing.Platform runner in `global.json`. Each project is printed with the
reason of its selection. It takes the options of `check` and these:

| Option | Meaning |
|--------|---------|
| `--affected` | Required |
| `--list` | Print the selection and build and run no test |
| `--project <name\|path>`, `--class <name>` | Instead of `--affected`: run one test project, or one of its classes |
| `--parallel-projects <count>` | How many test projects may run side by side |
| `--stop-at-first-failure` | Start no further project after one with a failed test |
| `--defer-project <name>`, `--defer-slower-than <seconds>` | Leave projects for later; the result is then not clean |
| `--exclude-trait <name=value>` | Leave out the tests with the trait and report them as not run (xUnit v3); repeatable |

`verify` runs the affected test projects, or the one of `--project`, and reports each failed CsCheck property and Coyote
scenario with a command that replays it. It takes the options of `check` but `--max-diagnostics`, and these:

| Option | Meaning |
|--------|---------|
| `--project <csproj>` | The only test project to run |
| `--test <Namespace.Class.Method>` | The only test to run (xUnit v3) |
| `--seed <seed>` | Replay a CsCheck seed; needs `--project` and `--test` |
| `--trace <file>` | Replay a Coyote trace inside the workspace; needs `--project` and `--test` |
| `--api <ref>` | Also list the breaking public API changes since the ref; needs the `Microsoft.DotNet.ApiCompat.Tool` local tool |
| `--mutants` | Also list the mutants of the changed files that no test catches; needs the `dotnet-stryker` local tool |

An incomplete exploration is unknown and a run without a test is not run. It writes concurrency reports and traces below
`.agentdotnet/` in the workspace.

`impact` loads the solution and lists the members and projects that use a type or member, and the test projects that
reach them with the reason of each. The symbol is a simple or qualified name, such as `Type.Member`, and the case
counts. A name that stands for several symbols, overloads included, lists them with their ids and ends with the code of a
wrong command line; pick one with `--id`, in single quotes, as an id can hold backticks and parentheses. It builds and
restores nothing, so restore the solution first. A solution that was not loaded whole is unknown and its lists are
partial. Uses by reflection or by name are not seen.

| Option | Meaning |
|--------|---------|
| `--id <id>` | The symbol to list, instead of looking the name up |
| `--json` | Write the result as JSON |
| `--max-results <count>` | How many entries of each list to report (20) |
| `-c`, `--configuration <name>` | The build configuration (`Debug`) |
| `--directory <path>` | The folder to start from |

`rename` and `change-signature` show what a rename or new parameters change, and write it only with `--apply`. A change
that would not compile, or that cannot be rewritten safely, is refused.

`mcp` serves the `check`, `affected_tests`, `verify`, `impact`, `rename` and `change_signature` tools to a Model Context Protocol client on standard input and output,
until the client closes it; only protocol messages go to standard output. The folder, solution and these options of
`check` and `test` are fixed at start, and no argument of a tool changes them: `--directory`, `--state-folder`,
`--prefix`, `--max-parallelism`, `-c`, `--max-diagnostics`, `--parallel-projects` and `--exclude-trait`. Calls run one after the other. Its
tools build, test and load repository code, so serve only a repository you trust.

`init` adds the analyzer package, in the version of the tool, to each `--project`; with central package management the
version goes to `Directory.Packages.props`. Without `--project` it lists the projects, changes nothing and ends as not
run. A file outside the workspace is refused, and a run that cannot change everything changes nothing.

| Option | Meaning |
|--------|---------|
| `--project <csproj>` | A C# project that gets the reference; repeatable |
| `--annotations` | Reference the annotations package too |
| `--claude-hooks` | Merge a Claude Code Stop hook into `.claude/settings.json`, keeping a `.bak` copy of the old file |
| `--claude-skill` | Write the skill `.claude/skills/agentdotnet/SKILL.md`; an existing one is kept |
| `--force` | Replace an existing skill |

`--prefix`, `--max-parallelism` and `-c` of `init` are written into the hook and the skill; `--json` and `--directory`
work as for `check`.

`hook stop` is what the Stop hook runs: it reads the hook input from standard input and runs `check`, never a test, once.
Findings keep Claude working; a check that is clean says nothing; one that is unknown or not run is reported without
blocking. It takes the options of `check` but `--json`.

A check is clean only when every affected project was loaded and built and left a current log without a finding. A
changed file that belongs to no project is listed but not checked, and a changed project file outside the solution makes
`check` and `test` unknown. A test run that writes no report is unknown; reference `Microsoft.Testing.Extensions.TrxReport`. A check
builds repository code, so run it only on a repository you trust.

## Output

Results go to standard output, in a compact form or as JSON. Messages about the tool itself go to standard error.

## Exit codes

| Code | Meaning |
|------|---------|
| 0 | Clean |
| 1 | Findings |
| 2 | Wrong command line |
| 3 | Unknown: the result cannot be trusted |
| 4 | Not run |
| 130 | Cancelled |
