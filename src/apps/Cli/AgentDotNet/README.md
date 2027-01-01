# GoldBull.Apps.Cli.AgentDotNet

The `agentdotnet` .NET tool, which gives AI coding agents and developers compact build and test feedback on a C# solution.

The tool is in development. It needs the .NET SDK and git, and has three commands:

```text
agentdotnet check [SOLUTION] [--base <ref>] [--json]
agentdotnet test --affected [SOLUTION] [--base <ref>] [--json] [--list]
agentdotnet verify [SOLUTION] [--project <csproj>] [--test <name>] [--seed <seed>] [--trace <file>] [--json]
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
| `--exclude-trait <name=value>` | Leave out the tests with the trait and report them as not run (xUnit v3); repeatable |

`verify` runs the affected test projects, or the one of `--project`, and reports each failed CsCheck property and Coyote
scenario with a command that replays it. It takes the options of `check` and these:

| Option | Meaning |
|--------|---------|
| `--project <csproj>` | The only test project to run |
| `--test <Namespace.Class.Method>` | The only test to run (xUnit v3) |
| `--seed <seed>` | Replay a CsCheck seed; needs `--project` and `--test` |
| `--trace <file>` | Replay a Coyote trace inside the workspace; needs `--project` and `--test` |

An incomplete exploration is unknown and a run without a test is not run. It writes concurrency reports and traces below
`.agentdotnet/` in the workspace.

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
