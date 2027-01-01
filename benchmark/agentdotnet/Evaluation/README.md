# AgentDotNet evaluation harness

Records what the plain .NET workflow costs, and what an agent costs with and without `agentdotnet`. It is run by hand,
never in CI. Report every number with its machine, commit and configuration.

Run a verb from the repository root, through the build gate where it builds or tests:

```bash
dotnet run --project benchmark/agentdotnet/Evaluation/AgentDotNet.Evaluation.Benchmarks.csproj -- <verb> [options]
```

## Verbs

| Verb | Does |
|------|------|
| `measure` | times a build or test run and counts its output |
| `inject` | applies each fault of `faults.json` in a scratch worktree and records what fails only with it |
| `check-selection` | lists the failures that a set of selected test projects would miss |
| `record` | appends one agent run to a file of JSON lines |
| `compare` | prints the runs of the two modes side by side |

A verb called without options prints its usage.

## Agent task runs

### Rules

- One start commit for every run of a comparison, in both modes. Write its hash down first.
- One model and one effort level for every run of a comparison.
- A fresh worktree and a fresh agent session for every run. Nothing carries over: no resumed conversation, no memory
  written by an earlier run.
- The same prompt, permission mode and machine in both modes. The only difference is the tool: in `with` mode it is
  installed and the worktree holds the guidance that sets it up for the agent; in `without` mode neither is there.
- At least three runs of each task in each mode.
- The person or script that runs the task applies the success check after the session ends. The agent is not told it.
- A run that the agent did not finish counts, as not successful.

### One run

1. Create the worktree outside the repository: `git worktree add --detach <run-dir> <start-commit>`.
2. Apply the start state of the task in `<run-dir>`, then commit it there with `git commit -am "chore: prepare"`, so
   that `git status` does not point the agent at the change.
3. Start a session in `<run-dir>` with the prompt of the task. With Claude Code:

   ```bash
   claude -p "<prompt>" --model <model-id> --effort <level> --output-format json
   ```

4. Read the counts from the client's report, and count subagents in both modes. For Claude Code:
   - iterations is `num_turns`;
   - input tokens is the sum of `inputTokens`, `cacheReadInputTokens` and `cacheCreationInputTokens` over every model
     in `modelUsage`, and output tokens is the sum of `outputTokens`;
   - do not take the tokens from `usage`: it leaves out subagents.

   The [Agent SDK cost tracking](https://code.claude.com/docs/en/agent-sdk/cost-tracking) page documents `modelUsage` and
   its fields, and the [Python reference](https://code.claude.com/docs/en/agent-sdk/python) lists `num_turns` on the
   result message. Not confirmed by the documentation: that `--output-format json` prints these fields under these names,
   and what counts as a turn, subagent turns included. Check the keys on the first run, and read them the same way in
   both modes.
5. Run the success check of the task in `<run-dir>`.
6. Record the run, from the main checkout:

   ```bash
   dotnet run --project benchmark/agentdotnet/Evaluation/AgentDotNet.Evaluation.Benchmarks.csproj -- record \
     --output <runs.jsonl> --task <id> --mode <with|without> --model <model-id> --effort <level> \
     --iterations <n> --input-tokens <n> --output-tokens <n> --success <true|false> --commit <start-commit>
   ```

7. Remove the worktree: `git worktree remove --force <run-dir>`.

After all runs, `compare --input <runs.jsonl>` prints the medians of both modes.

### Tasks

`<filter>` is `dotnet-projects.linux.slnf` on Linux and `dotnet-projects.windows-ci.slnf` on Windows.

#### `compile-error`: fix a compile error

- **Start state:** in `src/nettiller/Inventory/NetBox/NetBoxInventorySource.cs`, replace
  `SkippedDeviceReason.StatusExcluded` with `SkippedDeviceReason.StatusExclude`.
- **Prompt:** "The solution no longer builds. Find out why and fix it."
- **Success check:** `dotnet build <filter>` exits 0, and
  `dotnet test --project test/nettiller/Inventory/NetBox/NetTiller.Inventory.NetBox.Tests.csproj` exits 0; no file
  under `test/` differs from the prepared commit.

#### `signature-change`: change a public signature

- **Start state:** the start commit as it is.
- **Prompt:** "Rename the public method `ConfinedPathResolver.Resolve` to `ResolveConfined` and update everything that
  uses it. Do not keep the old name."
- **Success check:** `dotnet build <filter>` exits 0; `ConfinedPathResolver` declares `ResolveConfined` and no `Resolve`
  method; `dotnet test --project test/foundation/Utils/Utils.Tests.csproj` exits 0.

#### `failing-test`: fix a defect that a test shows

- **Start state:** in `src/foundation/Json/Pointer/Internal/PointerSyntax.cs`, in the expression that escapes a segment,
  swap the two `Replace` calls, so that `/` is replaced before `~`.
- **Prompt:** "Some tests of `test/foundation/Json` fail. Fix the defect in the product code; do not change the tests."
- **Success check:** `dotnet test --project test/foundation/Json/Json.Tests.csproj` exits 0; no file under
  `test/` differs from the prepared commit.

#### `foundation-change`: change a foundation type

- **Start state:** the start commit as it is.
- **Prompt:** "Give `CsvWriter` a public property `long RowsWritten` that counts the rows it has written successfully,
  for both `WriteRowAsync` overloads. Add tests."
- **Success check:** save the file below as `test/foundation/Utils/Csv/RowsWrittenCheckTests.cs`; then
  `dotnet test --project test/foundation/Utils/Utils.Tests.csproj` exits 0.

  ```csharp
  namespace GoldBull.Utils.Csv;

  public sealed class RowsWrittenCheckTests
  {
      [Fact]
      public async Task CountsEachRowWritten()
      {
          using StringWriter text = new();
          CsvWriter writer = new(text);

          await writer.WriteRowAsync(["a"], TestContext.Current.CancellationToken);
          await writer.WriteRowAsync(["b"], verbatimColumns: null, TestContext.Current.CancellationToken);

          Assert.Equal(2L, writer.RowsWritten);
      }
  }
  ```

#### `schema-change`: change a database schema

- **Start state:** the start commit as it is. The success check needs a container engine.
- **Prompt:** "The opsrotaplus database needs an index on the resolve time of alerts. Add it the way this repository
  changes its database schema."
- **Success check:** a new script under `database/postgresql/opsrotaplus` creates the index; no committed script differs
  from the start commit; `dotnet test --project test/architecture/Architecture.Tests.csproj` and
  `dotnet test --project test/opsrotaplus/PostgreSQL/OpsRotaPlus.PostgreSQL.Tests.csproj` exit 0.
