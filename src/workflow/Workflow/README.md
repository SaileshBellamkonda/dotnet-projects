# GoldBull.Workflow

A durable workflow engine for .NET: it records the history of your workflows in a store and replays it, so a
long-running process resumes after a restart. It has the authoring types, the worker and `IWorkflowClient`.

## Install

```bash
dotnet add package GoldBull.Workflow
```

## A workflow, a step and a worker

```csharp
using GoldBull.Workflow;
using GoldBull.Workflow.Attributes;
using GoldBull.Workflow.Builder;
using GoldBull.Workflow.Engine;
using GoldBull.Workflow.Store;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;

HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create("<connection string>"));
builder.Services.AddPostgreSqlWorkflowStore(options => options.HubName = "default");
builder.Services.AddWorkflowClient();
builder.Services.AddTransient<IGreetingSteps, GreetingSteps>();
builder.Services.AddWorkflowWorker(worker => worker
    .AddAnnotatedWorkflowsFrom(typeof(GreetingWorkflow))
    .AddAnnotatedStepsFromInterface<IGreetingSteps>());

IHost host = builder.Build();
await host.StartAsync();
IWorkflowClient client = host.Services.GetRequiredService<IWorkflowClient>();
await client.StartWorkflowAsync(nameof(GreetingWorkflow), "V1", new GreetingInput { Name = "Ada" });
await host.WaitForShutdownAsync();

public interface IGreetingSteps
{
    [Step(Name = "Greeting/Greet", Version = "V1")]
    Task<string> GreetAsync(string name);
}
public sealed class GreetingSteps : IGreetingSteps
{
    public Task<string> GreetAsync(string name) => Task.FromResult($"Hello, {name}");
}
public sealed record GreetingInput : BaseInput { public required string Name { get; init; } }
public sealed record GreetingResult : BaseResult { public required string Greeting { get; init; } }

[Workflow(Name = nameof(GreetingWorkflow), Version = "V1")]
public sealed class GreetingWorkflow : WorkflowBase<GreetingInput, GreetingResult>
{
    protected override async Task<GreetingResult> ExecuteAsync(WorkflowRunContext context, GreetingInput input)
    {
        IGreetingSteps steps = context.CreateClient<IGreetingSteps>();
        return new GreetingResult { Greeting = await steps.GreetAsync(input.Name) };
    }
}
```

A workflow body is replayed, so it must be deterministic: do I/O in steps, and take times and ids from the context.

## Works with

A store is required: `GoldBull.Workflow.Store.PostgreSQL` (used above) or `GoldBull.Workflow.Store.Http`, or
`GoldBull.Workflow.Store.InMemory` for demos and tests, which is not for production. Ready-made
steps are in `GoldBull.Workflow.Steps.Data`, `.Http`, `.Mail` and `.Ssh`. Not marked as compatible with native AOT.

## Documentation

- [Authoring guide](https://saileshbellamkonda.github.io/dotnet-projects/workflow/authoring-guide.html)
