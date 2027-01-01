# GoldBull.AgentDotNet.Concurrency

Structured concurrency for .NET: a task scope that owns the tasks started in it. The package is in development.

```bash
dotnet add package GoldBull.AgentDotNet.Concurrency
```

`TaskScope.RunAsync` runs a body that starts tasks with `Start`, and returns after every one of them has ended:

```csharp
await TaskScope.RunAsync(
    scope =>
    {
        _ = scope.Start(LoadOrdersAsync);
        _ = scope.Start(LoadStockAsync);
        return Task.CompletedTask;
    },
    cancellationToken);
```

When the body or a task throws, the token given to the tasks is cancelled and the first failure is rethrown once they
have all ended. Cancellation is cooperative: a task that ignores its token is still waited for.
