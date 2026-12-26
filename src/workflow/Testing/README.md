# GoldBull.Workflow.Testing

Test your workflows on the real engine, in memory. Nothing to install on the side and no test framework of its own, so
it works with any test runner.

- Timers, retry delays, approval timeouts and delayed starts are skipped instead of waited for.
- Steps can be replaced with fakes, and every step call is recorded.
- A wait that cannot finish fails and says what the workflow is waiting for.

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
