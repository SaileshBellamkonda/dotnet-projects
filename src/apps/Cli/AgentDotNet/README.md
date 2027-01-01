# GoldBull.Apps.Cli.AgentDotNet

The `agentdotnet` .NET tool, which gives AI coding agents and developers compact build and test feedback on a C# solution.

The tool is in development. It needs the .NET SDK and git, and has one command:

```text
agentdotnet check [SOLUTION] [--base <ref>] [--json]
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

A check is clean only when every affected project was loaded and built and left a current log without a finding. It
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
