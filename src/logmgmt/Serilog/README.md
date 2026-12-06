# GoldBull.LogMgmt.Serilog

A Serilog batching sink that sends an application's log events to a LogMgmt log service over gRPC. A typical use is to
route only audit entries to the central service and keep the rest in your ordinary logs.

## Install

```bash
dotnet add package GoldBull.LogMgmt.Serilog
```

## Usage

Register the gRPC client and the sink, then put the sink behind Serilog's batching. The argument of
`AddGrpcLogClientSerilogSink` is the application id sent with every entry. It must be a GUID.

```csharp
using GoldBull.LogMgmt;
using Serilog;
using Serilog.Configuration;
using Serilog.Core;
using Serilog.Filters;
using Log = GoldBull.Core.Logging.Log;

builder.Services.AddGrpcClient<Log.LogClient>(options => options.Address = new Uri("https://logs.example.com"));
builder.Services.AddGrpcLogClientSerilogSink("2b033518-9828-47e8-8fd7-5b21113465c1");

builder.Services.AddSerilog((services, configuration) => configuration
    .WriteTo.Console()
    .WriteTo.Logger(audit =>
    {
        audit.Filter.ByIncludingOnly(Matching.WithProperty<bool>("Audit", value => value));
        audit.WriteTo.Sink(services.GetRequiredService<IBatchedLogEventSink>(), new BatchingOptions
        {
            BatchSizeLimit = 50,
            BufferingTimeLimit = TimeSpan.FromSeconds(10),
        });
    }));
```

`AddSerilog` comes from `Serilog.Extensions.Hosting` and the console sink from `Serilog.Sinks.Console`.

Keep a filter on this sink. The gRPC client that sends the entries also logs, and without a filter those entries are
sent too. Delivery is not guaranteed: events are held in memory, so flush Serilog before the application stops.

## Works with

- A running log service built with `GoldBull.LogMgmt.Grpc`.
- `GoldBull.LogMgmt.Abstractions`: the gRPC stubs (installed with this package).
- `GoldBull.Logging.Abstractions`: its `AuditScope` logger extension marks entries with `Audit = true`.

## Documentation

[LogMgmt guide: sending logs with Serilog](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/logmgmt.md#4-sending-logs-with-serilog)
