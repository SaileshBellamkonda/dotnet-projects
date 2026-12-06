# GoldBull.DTFx.Core

The base library for writing activities and orchestrations on the Durable Task Framework (`DurableTask.Core`), hosted
by the `LLL.DurableTask` worker. It gives you typed base classes, registration of every `[Activity]` method of an
interface, and typed activity clients, so an orchestration never spells an activity name as a string.

## Install

```bash
dotnet add package GoldBull.DTFx.Core
```

## Usage

```csharp
using GoldBull.DTFx.Core;
using Microsoft.Extensions.DependencyInjection;

public interface IGreetingActivities
{
    [Activity(Name = "Greeting/Say", Version = "V1")]
    Task<string> SayV1Async(string name);
}

public sealed class GreetingActivities : IGreetingActivities
{
    public Task<string> SayV1Async(string name) => Task.FromResult($"Hello {name}");
}

public record GreetingInput(string Name) : BaseInput;
public record GreetingResult(string Text) : BaseResult;

[Orchestration(Name = "Greeting", Version = "V1")]
public sealed class GreetingOrchestration : OrchestrationBase<GreetingInput, GreetingResult>
{
    protected override async Task<GreetingResult> ExecuteAsync(EOrchestrationContext context, GreetingInput input)
    {
        IGreetingActivities activities = context.CreateClient<IGreetingActivities>();
        string text = await activities.SayV1Async(input.Name).ConfigureAwait(true);
        return new(text);
    }
}

// registration
services.AddTransient<IGreetingActivities, GreetingActivities>();
services.AddDurableTaskWorker(worker =>
{
    worker.AddAnnotatedActivitiesFromInterface<IGreetingActivities>();
    worker.AddAnnotatedOrchestrationsFrom(typeof(GreetingOrchestration));
});
```

`[Activity]`, `[Orchestration]` and `EOrchestrationContext` are global aliases added by this package. Use
`context.CreateRetryableClient<T>(retryOptions)` for calls that are safe to repeat. The library also has
`AddOrchestrationActivities` (read the state of instances and purge them) and `AddCleanupOrchestration`.

## What you also need

- An orchestration backend for the worker: an `LLL.DurableTask` storage package or its gRPC server client
  (`LLL.DurableTask.Server.Grpc.Client`). This library does not include one.
- Ready-made activities, if wanted: `GoldBull.DTFx.Activities.Data`, `.Http`, `.Mail` and `.Ssh`.

## Documentation

- [DTFx overview](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/dtfx/index.md)
- [Authoring guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/dtfx/authoring.md)
