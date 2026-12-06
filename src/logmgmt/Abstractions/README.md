# GoldBull.LogMgmt.Abstractions

The shared contract of LogMgmt, a service that collects log entries over gRPC and stores them centrally. Reference it to
write your own log store, or to call the log service from your own client code.

It holds:

- `LogEntry` and `ILogRepository` (namespace `GoldBull.LogMgmt`): one entry, and the write-only contract a store implements.
- The protobuf messages and the client and server stubs of the gRPC `Log` service (namespace `GoldBull.Core.Logging`),
  with a `Write` call for one entry and a `Stream` call for many.

## Install

```bash
dotnet add package GoldBull.LogMgmt.Abstractions
```

## Writing your own store

```csharp
using GoldBull.LogMgmt;

public sealed class ConsoleLogRepository : ILogRepository
{
    public Task WriteAsync(LogEntry logEntry, CancellationToken cancellationToken = default)
    {
        Console.WriteLine($"{logEntry.Timestamp:O} {logEntry.Level} {logEntry.Message}");
        return Task.CompletedTask;
    }

    public async Task WriteAsync(IReadOnlyList<LogEntry> logEntries, CancellationToken cancellationToken = default)
    {
        foreach (LogEntry logEntry in logEntries)
        {
            await WriteAsync(logEntry, cancellationToken);
        }
    }
}
```

## Works with

- `GoldBull.LogMgmt.Grpc`: the server side of the `Log` service.
- `GoldBull.LogMgmt.PostgreSQL`: a ready-made `ILogRepository`.
- `GoldBull.LogMgmt.Serilog`: a Serilog sink that sends events to the service.

This package brings `Google.Protobuf` and `Grpc.Core.Api` but no gRPC client. A project that creates a channel itself
also needs `Grpc.Net.Client`.

## Documentation

[LogMgmt guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/logmgmt.md)
