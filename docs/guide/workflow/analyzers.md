# Workflow analyzer

A workflow is run again from its history, so it has to make the same decisions every time. `GoldBull.Workflow.Analyzers`
reports code that would not, such as reading the clock or touching a file, while you write it.

It is opt-in: `GoldBull.Workflow` does not depend on it. Add it to the project that holds your workflows:

```bash
dotnet add package GoldBull.Workflow.Analyzers
```

It is a development dependency. Keep `PrivateAssets="all"` on its `PackageReference`, so your own packages do not pass it
on.

## What it looks at

- Every method of a class that derives from `WorkflowDefinition`, which includes `WorkflowBase`.
- Every method with a `WorkflowRunContext` parameter.
- Classes and structs nested in a workflow that keep the context.
- The lambdas and local functions inside all of these.

Steps and entities are not checked. The analyzer does not follow calls into other methods, so a helper method without a
context parameter is not analyzed, even when a workflow calls it. A clean build does not prove that a workflow is
deterministic. [Replay a recorded history](testing.md#replay-a-history) to check a change against what ran before.

## Rules

Every rule is a warning.

| Id | Reports | Use instead |
|---|---|---|
| GBWF001 | the current time: `DateTime`, `DateTimeOffset`, `TimeProvider`, `Stopwatch`, `Environment.TickCount` | `context.CurrentUtcDateTime` |
| GBWF002 | `Guid.NewGuid`, `Guid.CreateVersion7` | `context.NewGuid()` |
| GBWF003 | `Random`, `RandomNumberGenerator`, `Enumerable.Shuffle`, random file names | `context.NewGuid()` or a step |
| GBWF004 | `Task.Run`, `StartNew`, threads, the thread pool, `Parallel`, PLINQ, `Task.Delay`, `Task.WaitAsync` with a timeout, `Thread.Sleep`, timers, a timed `CancellationTokenSource` | `context.CreateTimer` or a step |
| GBWF005 | `ConfigureAwait(false)` and `ConfigureAwaitOptions` without `ContinueOnCapturedContext` | `ConfigureAwait(true)` |
| GBWF006 | `.Result`, `.Wait()`, `.GetAwaiter().GetResult()` | `await` |
| GBWF007 | files and directories, `HttpClient`, sockets, `Dns`, database connections and commands, `Process`, `Console`, `Environment` | a step |
| GBWF008 | writing static state, and reading static state that can change | input or a step result |
| GBWF009 | string hash codes, also through a string comparer, `HashCode`, process and thread ids | `context.HashAsync` |

- `.Result` is reported also after `await Task.WhenAll`. Await the task again to read its value.
- A seeded `new Random(seed)` is reported too: it repeats its sequence only while the runtime keeps its algorithm, and the
  history does not record the values.
- GBWF007 judges the types it lists, not every way to reach outside.

## Suppressing a finding

Fix the code where you can. Where a finding is right about the construct and it cannot change what the workflow does,
suppress it on the narrowest member and say why.

One such case is a static set of telemetry instruments that the workflow only writes to. GBWF008 reports it when its type
holds state that can change, such as a collection, because the analyzer does not know that the workflow reads nothing
back:

```csharp
[SuppressMessage("GoldBull.Workflow", "GBWF008:Static state used in workflow code",
    Justification = "The static instrument set only records metrics. The workflow reads nothing from it, so a replay cannot take another path.")]
protected override async Task<OrderResult> ExecuteAsync(WorkflowRunContext context, OrderInput input)
{
    if (!context.IsReplaying)
    {
        _metrics.OrderStarted();
    }

    // ...
}
```

The `IsReplaying` check keeps a replay from counting the same event twice. The suppression does not apply to a value that
the workflow reads from static state and then acts on: pass that in as input or as a step result.
