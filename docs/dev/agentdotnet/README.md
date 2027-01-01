# AgentDotNet

AgentDotNet is a product for feedback after a change to a C# solution. An AI coding agent or a developer gets
compact diagnostics, the affected tests, extra correctness checks and failures that can be replayed, through a command line
tool and MCP.

> [!IMPORTANT]
> AgentDotNet is in development and not released. What this page marks as planned does not exist yet; the
> [guide](../../guide/agentdotnet/index.md) says how the tool behaves.

## Goals and non-goals

Goals:

- After a change, report quickly what broke: build and analyzer diagnostics, affected tests, replayable failures.
- Make correctness checks the compiler does not make: declared effects, concurrency and disposal rules, property and
  concurrency tests.
- Offer the same features to any agent through a command line tool and MCP, with Claude Code integration first.
- Show the benefit by measuring the tool against plain `dotnet build` and `dotnet test`.

The tool works on Linux and Windows with any SDK-style solution on .NET 10 or later.

Not goals:

- A new language or a compiler fork.
- An agent orchestrator, a patch manager or a change history. Agents, git and worktrees do that work.
- Proof that an application is correct.
- A semantic editor that replaces ordinary text edits. Code intelligence stays narrow: impact, affected tests,
  diagnostics, and, as planned, rename and signature change.

## Projects

The libraries live in `src/agentdotnet/<Project>` with the package and namespace `GoldBull.AgentDotNet.<Project>`, and
their tests in `test/agentdotnet/<Project>`. `Generators` is planned and does not exist yet.

| Project | Holds | Constraints |
|---|---|---|
| `Abstractions` | diagnostic, selection and result contracts | contract tier, no packages |
| `Annotations` | effect, ownership and refinement attributes | also targets `netstandard2.0`, no packages |
| `Analyzers` | Roslyn rules; code fixes are planned | `netstandard2.0`, Roslyn 4.4.0 |
| `Concurrency` | `TaskScope` | AOT claim only if measured clean |
| `Workspace` | solution load, symbols, references, impact; rename is planned | uses `MSBuildWorkspace` |
| `Execution` | build and test runner, diagnostics, test selection; a coverage map is planned | uses `Abstractions` |
| `Verification` | Coyote test helpers | for consumer test projects only |
| `Mcp` | MCP tools over the services | uses `Execution` and `Workspace` |
| `Generators` | incremental source generators (planned) | `netstandard2.0`, Roslyn 4.4.0 |

The tool itself is an app in `src/apps/Cli/AgentDotNet`, a composition root only. Its command is `agentdotnet` and its
package follows the naming rule of apps, `GoldBull.Apps.Cli.AgentDotNet`. `Analyzers` ships the same way as
`Workflow.Analyzers`.

Annotations and analyzers are used inside this product and a sample only, while the command line tool runs on any
solution, this repository included. Effect detection shared with `Workflow.Analyzers` is linked source files
under `src/foundation/AnalyzerSources/`, with no project or package of its own.

## Commands

| Command | Does |
|---|---|
| `check` | builds the affected projects with analyzers and reports diagnostics as JSON or compact text |
| `test --affected` | selects test projects from the change, runs them and explains each choice |
| `verify` | runs property and concurrency tests and reports seeds or traces with a replay command |
| `impact` | lists what references a symbol and which tests reach it |
| `init` | adds the analyzer reference and, only if asked, Claude Code hooks and a skill |
| `mcp` | serves check, affected tests, verify and impact as MCP tools |
| `report` | says what was proven, tested and left unverified (planned after the other commands) |

The hooks that `init` writes never run the full test suite. Rename and signature change are planned; they are to show a
preview and apply it only on request.

## Data flow

The path of one run:

1. Take the changed files from git.
2. Find the projects that own them by MSBuild evaluation.
3. Add the affected projects: the reverse edges of the `ProjectGraph`, then the [widening rules](#widening-rules).
4. Build through the configured command prefix, within the configured parallelism cap.
5. Read one SARIF file per project, the build log and the test report.
6. Deduplicate, group by cause and cap the diagnostics, with a fix hint where one is known.
7. Return the result through the command line tool or MCP.

## Diagnostics and outcomes

Compiler and analyzer findings come from SARIF (`ErrorLog`, one file per project, written under `obj`). Restore and
MSBuild errors are not in SARIF and come from the build log. An up-to-date project does not compile again, so its SARIF
file is the one of its last compile. A stale file is deleted before the build, so that the project compiles again.

| Outcome | Meaning |
|---|---|
| `clean` | the diagnostics are current and there are none |
| `findings` | there are diagnostics to report |
| `unknown` | diagnostics are missing or stale |
| `not run` | a build or test did not run |

A missing or stale result is never reported as `clean`. Where a command stops, each outcome has its own exit code, so that
a build or test that could not run differs from both success and failure.

Analyzer rules use the ids `GBAGnnn`: `GBAG0nn` for effects and `GBAG1nn` for concurrency, disposal and ownership.
`GBAG2nn` is reserved for the planned rules of refinement types.

## Widening rules

Test selection is conservative. It selects every test project that reaches a changed project, widens when unsure and
explains each choice. CI keeps the full suite, and coverage data does not support a claim that no failing test is missed.

- A build-wide file (`Directory.*.props`, `Directory.*.targets`, `global.json`, `.editorconfig`) selects everything.
- A changed file that no project owns selects everything, unless it is declared irrelevant.
- A test project that reads files it does not reference (`test/architecture`, schema tests over `database/postgresql`)
  declares those inputs, or it always runs.
- Documentation and editor files are irrelevant by default: `**/*.md`, `.github/**`, `.vscode/**`, `**/.gitignore` and
  `**/.gitattributes`. `ExecutionSettings.IrrelevantFiles` replaces the list, and a declared input still selects its test project.
- A tier that is filtered out, and a run that executes no test (exit code 8 of Microsoft.Testing.Platform), are reported
  as `not run`.

A later coverage map may narrow the selection to test classes. A stale map falls back to the whole project. Selection sits
behind an interface, so that a future `dotnet test` feature can replace it.

## Effects

`[Effects(EffectKinds.Database | EffectKinds.Network)]` on a member or type states what it may do. `EffectKinds` covers
`None` (pure), `Database`, `Network`, `FileSystem`, `ExternalState`, `Clock`, `Randomness`, `Process` and `Unknown`.

Effects are checked declarations, not proof. The attribute is opt-in, and the analyzer checks only the members and types
that declare it, against the code it can see. It cannot see through delegates, reflection or unannotated assemblies. The
first stage checks direct use of an effect. Propagation through calls, a catalogue of external APIs and a code fix come
later.

## Concurrency, ownership and refinement

- `TaskScope` is a small structured concurrency library. When a child fails or the deadline passes, the scope cancels the
  other children, awaits them and surfaces the failures.
- Analyzers report a task that is neither awaited nor handed to a scope, a scope that leaves its block, a child
  that ignores the token of its scope, and a disposable whose ownership is dropped. The existing rules CA2000, CA2213 and
  CA2016 are enabled and not duplicated.
- Planned: a type marked as a refinement gets a generated validating constructor, and the analyzer reports a way that bypasses it.
  Contracts are predicate methods named with `nameof`. There is no method weaving.

## Verification

Property tests use CsCheck directly, with no package of ours around it. `verify` reads the failure, prints
`CsCheck_Seed` with a test filter and sets `CsCheck_Threads` to the parallelism cap.

Concurrency tests use Coyote with its JSON report and verdict. Coyote is systematic concurrency testing, not model
checking: it explores schedules and proves nothing. An incomplete exploration is reported as incomplete, not as a pass.

Each claim in the planned verification report carries one label:

| Label | Use |
|---|---|
| proven | only for what is established for every case; a passing test never earns it |
| tested | checked by tests or schedule exploration, on the cases that ran |
| unverified | not checked |

## Safety

A build or a test runs code of the repository, so running the tool on a solution means trusting that code.

- The MCP server offers no arbitrary command, no package publishing and no write outside the workspace.
- Paths outside the workspace are refused.
- Diagnostic and test text is data, not instructions.
- Secrets are redacted from the output.
