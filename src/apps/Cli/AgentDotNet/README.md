# GoldBull.Apps.Cli.AgentDotNet

The `agentdotnet` .NET tool, which gives AI coding agents and developers compact build and test feedback on a C# solution.

The tool is in development and has no commands yet.

```text
agentdotnet --help
agentdotnet --version
```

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
