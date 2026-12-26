# GoldBull.Workflow.Testing

Test your workflows on the real engine, in memory. Nothing to install on the side and no test framework of its own, so
it works with any test runner.

- Timers, retry delays, approval timeouts and delayed starts are skipped instead of waited for.
- Steps can be replaced with fakes, and every step call is recorded.
- A wait that cannot finish fails and says what the workflow is waiting for.
- A recorded history replays against your current code, which finds changes that running instances cannot take.

## Install

Add it to your test project:

```bash
dotnet add package GoldBull.Workflow.Testing
```

## Usage

Register your workflows and steps as you do for a worker, then run them:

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

A fake does not repeat a step the way a failing worker would, so these tests do not prove that a step is safe to run
twice.

## Replay

Take a history from the test environment, from the answer of the history route of the workflow API (without
`summary=true`), or from a state store, and replay it against the workflows as they are now:

```csharp
using FileStream file = File.OpenRead("order-1001.history.json");

new WorkflowReplayer(builder => builder.AddAnnotatedWorkflowsFrom(typeof(OrderWorkflow)))
    .Replay(WorkflowHistory.Load(file))
    .EnsureDeterministic();
```

`Save` writes such a file. A history holds the inputs and results of your workflows. `Save` masks properties named like
secrets, which helps but does not guarantee that none is left, so check a file before you share or commit it.

## Limits

Fakes do not repeat a step, and replay does not detect a changed step input. The full guide, with time skipping and what
these tests do not prove: [Testing workflows](https://saileshbellamkonda.github.io/dotnet-projects/workflow/testing.html).
