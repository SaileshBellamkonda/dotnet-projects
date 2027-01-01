# GoldBull.AgentDotNet.Mcp

The AgentDotNet services as Model Context Protocol (MCP) tools.

This package is in development.

`McpToolServer.RunAsync` serves the tools of one workspace over a transport of the MCP C# SDK, until the client closes it.
`McpToolSettings` fixes the folder, solution, command prefix, parallelism cap, configuration and size caps at start; no
argument of a tool changes them.

| Tool | Arguments | Result |
|------|-----------|--------|
| `check` | `baseRef` | The JSON of `agentdotnet check --json` |
| `affected_tests` | `baseRef`, `listOnly` | The JSON of `agentdotnet test --affected --json` |

Calls run one after the other. Both tools build, and `affected_tests` runs tests, so serve only a repository you trust.
The application registers MSBuild with `MSBuildLocator` before the first call, and keeps its logs off the stream of the
transport.
