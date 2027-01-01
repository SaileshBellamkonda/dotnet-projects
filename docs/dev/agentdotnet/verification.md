# AgentDotNet verification

What `agentdotnet verify` runs, how it reports a failed property or concurrency test and how a test project is set up for
it. A passed run covers the inputs and schedules that were tried; no result is a proof.

## Running

```text
agentdotnet verify [SOLUTION] [--base <ref>]
agentdotnet verify --project <csproj> [--test <Namespace.Class.Method>]
agentdotnet verify --project <csproj> --test <name> --seed <seed>
agentdotnet verify --project <csproj> --test <name> --trace <file>
```

Without `--project` the test projects that the change reaches are run, selected as in [test selection](test-selection.md).
Every test of a project runs, not only the property and concurrency tests. `--test` needs xUnit v3.

The runs go through the command prefix (`--prefix=<argument>`) and the parallelism cap (`--max-parallelism`), which is
also set as `CsCheck_Threads`. A replay command names neither: add them again where they are needed. `CsCheck_Threads`
does not serialize a `SampleParallel` property.

## Results

| Found | Outcome | Label | Exit code |
|-------|---------|-------|-----------|
| A failed test or property, or a concurrency bug | `findings` | `tested` | 1 |
| Everything that ran passed | `clean` | `tested` | 0 |
| An incomplete exploration, an unreadable report or a trace that no test replayed | `unknown` | `unverified` | 3 |
| Nothing was executed | `not run` | `unverified` | 4 |

Every project and every concurrency report carries its own label. The stronger outcome wins: `findings`, then `not run`,
then `unknown`.

## Property tests

Write them with [CsCheck](https://github.com/AnthonyLloyd/CsCheck), directly. A failure is reported with its seed and
`verify ... --seed`, which sets `CsCheck_Seed` on the test process. The raw form is
`dotnet test --project <csproj> -e CsCheck_Seed=<seed> --filter-method <name>`; some .NET 10 SDKs ignore `-e` without a
launch profile.

A replay is judged by whether the test fails, not by an equal seed. A `SampleParallel` failure may not reproduce, so a
replay that passes does not show a fix.

## Concurrency tests

A test project references `GoldBull.AgentDotNet.Verification` and has Coyote rewrite its assembly after each build. Add
the tool to the repository once:

```text
dotnet new tool-manifest
dotnet tool install Microsoft.Coyote.CLI --version 1.8.0
```

Then add the target to the test project:

```xml
<PropertyGroup>
	<CopyLocalLockFileAssemblies>true</CopyLocalLockFileAssemblies>
</PropertyGroup>

<Target Name="RewriteForCoyote" AfterTargets="Build" Condition=" '$(DesignTimeBuild)' != 'true' and '$(TargetFramework)' != '' ">
	<Exec Command="dotnet tool restore" />
	<Exec Command="dotnet coyote rewrite &quot;$(TargetPath)&quot;" EnvironmentVariables="COYOTE_CLI_TELEMETRY_OPTOUT=1" />
</Target>
```

A test runs its scenario and asserts the verdict:

```csharp
ConcurrencyTestResult result = await ConcurrencyTest.RunAsync(async () =>
{
	Counter counter = new();
	await Task.WhenAll(counter.IncrementAsync(), counter.IncrementAsync());
	Assert.Equal(2, counter.Value);
});

Assert.Equal(ConcurrencyVerdict.Passed, result.Verdict);
```

A scenario passed as a method group needs `ConcurrencyTestOptions.TestName` set to the test method, which the replay
command filters on. Code in an assembly that is not rewritten is not explored.

`verify` collects the JSON reports and traces in a new folder below `.agentdotnet/` in the workspace. That folder ignores
itself for git and is not cleaned up: delete it when the traces are no longer needed. `--trace` replays one schedule, so
a replay without a bug is reported as incomplete. The trace must lie inside the workspace.
