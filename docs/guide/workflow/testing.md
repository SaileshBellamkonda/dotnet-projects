# Testing workflows

`GoldBull.Workflow.Testing` runs your workflows on the real engine over an in-memory store. It needs no server, database
or container, and no test framework of its own. Add it to your test project:

```bash
dotnet add package GoldBull.Workflow.Testing
```

It does two things. A `WorkflowTestEnvironment` runs workflows and skips the time they wait. A `WorkflowReplayer`
replays a recorded history against the code you have now.

## Run a workflow

Register workflows and steps as you do for a worker, then start an instance and wait for it:

```csharp
await using WorkflowTestEnvironment environment = await WorkflowTestEnvironment.StartAsync(
    builder => builder
        .AddAnnotatedWorkflowsFrom(typeof(OrderWorkflow))
        .AddAnnotatedStepsFromInterface<IOrderSteps>(),
    new WorkflowTestEnvironmentOptions
    {
        ConfigureServices = services => services.AddSingleton<IOrderSteps, FakeOrderSteps>(),
    });

OrderResult? result = await environment.RunAsync<OrderResult>("Order", "1.0", new OrderInput { Id = "1001" });
```

Use one environment per test and dispose it, which stops the worker. `environment.Client` is a `WorkflowClient` over the
same store, so you start instances, raise events and resolve approvals as your application does. A wait that does not
finish within `RealTimeout` (30 seconds of real time by default) fails and says what the workflow is waiting for.

## Skip time

While `WaitForCompletionAsync` or `RunAsync` waits and nothing can run, the environment moves its clock to the next time
something is due: a timer, a delayed retry, an approval timeout or a delayed start. An approval with a deadline of seven
days times out within the test. `environment.UtcNow` tells how far the clock has moved.

```csharp
WorkflowInstanceId instance = await environment.Client.StartWorkflowAsync("Purchase", "1.0", input);

WorkflowSnapshot state = await environment.WaitForCompletionAsync(instance.InstanceId);
```

To act while a workflow waits, run to idle first, then act, then wait. An event raised from another task while a wait
runs races the skip, so the deadline can pass before the event arrives.

```csharp
await environment.RunToIdleAsync();

WorkflowApprovalQueryResult pending = await environment.Client.QueryApprovalsAsync(
    new WorkflowApprovalQuery { InstanceId = instance.InstanceId, Statuses = [WorkflowApprovalStatus.Pending] });
await environment.Client.ResolveApprovalAsync(
    pending.Approvals[0].Request.ApprovalId, new ApprovalResult(ApprovalDecision.Approve, "fine"), "lead");

WorkflowSnapshot state = await environment.WaitForCompletionAsync(instance.InstanceId);
```

- `RunToIdleAsync` runs everything that can run and leaves the clock where it is.
- `AdvanceAsync` moves the clock by a given amount and runs what comes due on the way. Schedules, by cron expression or
  interval, fire only through `AdvanceAsync`, and only when you register the scheduler with `AddWorkflowScheduler`.
- With `AutoSkip = false` in the options, a wait never moves the clock.

Make one wait at a time.

## Fake steps

For a step of an annotated step interface, register a fake implementation of the interface through
`ConfigureServices`, as in the first example. This also works for the steps of a step package, such as
`IConnectionSteps` after `AddConnectionSteps`.

For a step you know only by name and version, register a function with `AddFakeStep`:

```csharp
builder.AddFakeStep("Reserve", "1", static call => new Reservation { Id = call.InstanceId });
```

A name and version can be registered once. A step that a step package registers therefore cannot be faked by name: fake
its method-step interface through the services.

`environment.StepCalls` lists every run of a step, of a fake and of a real one, with its name, version, input and
instance. A retried step appears once for each attempt.

## Replay a history

A running instance is replayed from its history on every turn. A change to a workflow that no longer matches that
history fails the instance. `WorkflowReplayer` finds this before you deploy:

```csharp
using FileStream file = File.OpenRead("order-1001.history.json");

new WorkflowReplayer(builder => builder.AddAnnotatedWorkflowsFrom(typeof(OrderWorkflow)))
    .Replay(WorkflowHistory.Load(file))
    .EnsureDeterministic();
```

A history comes from one of these:

- `ExportHistoryAsync` of a test environment.
- The history route of the workflow API, read with `WorkflowHistory.FromApiResponse`. Pass the full history, all pages
  in order. A summary (`summary=true`) is abridged and cannot be replayed.
- A state store, with `WorkflowHistory.FromStoreAsync`.

`Save` writes a history as a file that `Load` reads.

> [!WARNING]
> A history holds the inputs, event data and results of your workflows, which may include personal data. `Save` masks
> properties named like secrets (`password`, `token` and a few more). That is best effort: a secret under another name,
> in an error message or in a payload that is not JSON stays. Check a file before you share or commit it.

A masked value can send the code down another branch. `WorkflowReplayResult.UsedRedactedHistory` says that the history
was masked, so a finding over it can be false.

## What these tests do not prove

- Fakes do not repeat a step the way a failing worker does. Steps run at least once in production, and these tests do
  not show that a step is safe to run twice.
- Replay compares the kind and name of each piece of work, and how the workflow ends. A changed input of a step is not
  detected.
- A replay runs the workflow code in the test process. Whatever the body does besides scheduling work, such as reading a
  file, happens there.
- The in-memory store is not PostgreSQL. It does not show that your schema, scripts or database load behave the same.
