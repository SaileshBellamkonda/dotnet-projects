# AgentDotNet

AgentDotNet gives AI coding agents and developers compact build and test feedback on a C# solution. It is in
development.

It has these parts:

- 📦 `agentdotnet`, a command line tool that builds what a change reaches, runs the affected tests, replays property and
  concurrency failures and lists what uses a symbol.
- 📦 An [MCP server](mcp.md) in the same tool, which offers those operations to an agent.
- 📦 [Analyzers](analyzers.md) for declared effects, task handling and ownership, with their attributes and the
  `TaskScope` type.
- 📦 `GoldBull.AgentDotNet.Verification`, which runs a concurrency scenario under [Coyote](https://github.com/microsoft/coyote).

## Pages

| Page | Content |
|------|---------|
| [Install and set up](getting-started.md) | Installing the tool, `init` and the first runs |
| [Command reference](commands.md) | Every command, option, exit code and limit |
| [Instructions for agents](agent-instructions.md) | What an agent should run and when |
| [Analyzers](analyzers.md) | The `GBAG` rules |
| [Refinement types](refinement-types.md) | Generated validating constructors and the ways around them |
| [MCP server](mcp.md) | Registering the server with an agent |

## What a result means

A clean result says that the things that were checked showed no problem. It is not proof that the code is correct.

- The analyzers check only code that opts in, or uses the type or attribute a rule is about. The effect rule looks at
  direct use and does not follow calls.
- `check` builds the projects that the change reaches. A changed file that no project owns
  [triggers no build](commands.md#files-that-no-project-owns).
- `test` selects whole test projects from project references and declared inputs. It does not see what code reaches by
  reflection or by reading a file at run time, so keep the full test run in CI.
- A property test covers the inputs it generated, and a concurrency test the schedules it explored.
- Redaction of secrets in the output covers known shapes only.

> [!WARNING]
> Building and testing run code of the repository (MSBuild targets, analyzers, source generators and tests) with your
> rights. Run the tool only on a repository you trust.
