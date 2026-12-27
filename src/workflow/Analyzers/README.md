# GoldBull.Workflow.Analyzers

A Roslyn analyzer for workflows built on GoldBull.Workflow. A workflow is run again from its history, so it has to make
the same decisions every time. The analyzer reports the code that would not, such as reading the clock or touching a
file, while you write it.

It is opt-in: `GoldBull.Workflow` does not depend on it.

## Install

Add it to the project that holds your workflows:

```bash
dotnet add package GoldBull.Workflow.Analyzers
```

`GoldBull.Workflow.Analyzers` is a development dependency; keep `PrivateAssets="all"` on its `PackageReference`.

## What it checks

It looks at every method of a class that derives from `WorkflowDefinition` (which includes `WorkflowBase`), at every
method with a `WorkflowRunContext` parameter, at the classes and structs nested in a workflow that keep the context, and
at the lambdas and local functions inside all of them. Steps and entities are not checked. It does not follow calls into
other methods, so any other helper without a context parameter is not checked.

| Id | Reports | Use instead |
|---|---|---|
| GBWF001 | the current time: `DateTime`, `DateTimeOffset`, `TimeProvider`, `Stopwatch`, `Environment.TickCount` | `context.CurrentUtcDateTime` |
| GBWF002 | `Guid.NewGuid`, `Guid.CreateVersion7` | `context.NewGuid()` |
| GBWF003 | `Random`, `RandomNumberGenerator`, `Enumerable.Shuffle`, random file names | `context.NewGuid()` or a step |
| GBWF004 | `Task.Run`, `StartNew`, threads, the thread pool, `Parallel`, PLINQ, `Task.Delay`, `Task.WaitAsync` with a timeout, `Thread.Sleep`, timers, a timed `CancellationTokenSource` | `context.CreateTimer` or a step |
| GBWF005 | `ConfigureAwait(false)` and `ConfigureAwaitOptions` without `ContinueOnCapturedContext` | `ConfigureAwait(true)` |
| GBWF006 | `.Result`, `.Wait()`, `.GetAwaiter().GetResult()` | `await` |
| GBWF007 | `File`, `Directory`, `FileStream`, `FileInfo`, `DirectoryInfo`, `StreamReader` and `StreamWriter` over a path, `HttpClient`, `Socket`, `TcpClient`, `UdpClient`, `Dns`, database connections and commands, `Process`, `Console`, `Environment` | a step |
| GBWF008 | writing static state, and reading static state that can change | input or a step result |
| GBWF009 | string hash codes, also through a string comparer, `HashCode`, process and thread ids | `context.HashAsync` |

`.Result` is reported also after `await Task.WhenAll`: await the task again to read its value.

A seeded `new Random(seed)` is reported too: it repeats its sequence only while the runtime keeps its algorithm, and
the history does not record the values.

GBWF007 judges the types it lists, not every way to reach outside.

The guide page, with how to suppress a finding:
[Workflow analyzer](https://saileshbellamkonda.github.io/dotnet-projects/workflow/analyzers.html).
