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
| `verify` | `project`, `test`, `seed`, `trace` | The JSON of `agentdotnet verify --json` |
| `impact` | `symbol`, `id` | The JSON of `agentdotnet impact --json` |
| `rename` | `symbol`, `newName`, `id`, `previewId` | The JSON of `agentdotnet rename --json` |
| `change_signature` | `symbol`, `parameters`, `id`, `previewId` | The JSON of `agentdotnet change-signature --json` |

`rename` and `change_signature` write files only on a call with the `previewId` of an earlier preview.

Every string of a result has its secrets redacted and is cut at 4,000 characters. Lists hold at most
`McpToolSettings.MaxResults` entries; what is left out is counted in an `omitted...` property.

Calls run one after the other. Every tool runs code of the repository, so serve only a repository you trust.
The application registers MSBuild with `MSBuildLocator` before the first call, and keeps its logs off the stream of the
transport.
