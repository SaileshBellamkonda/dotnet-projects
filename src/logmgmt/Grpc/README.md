# GoldBull.LogMgmt.Grpc

The server side of the LogMgmt `Log` service. Map `GrpcLogApi` in an ASP.NET Core application to receive log entries
from other applications, one at a time or as a stream, and write them to the `ILogRepository` you register.

## Install

```bash
dotnet add package GoldBull.LogMgmt.Grpc
```

## Hosting the service

This example stores the entries with `GoldBull.LogMgmt.PostgreSQL`. The host also needs the `Grpc.AspNetCore` package.

```csharp
using GoldBull.LogMgmt;
using Npgsql;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(builder.Configuration.GetConnectionString("logs")!));
builder.Services.AddLogManagementPostgreSqlInfrastructure();
builder.Services.AddGrpc();

WebApplication app = builder.Build();
app.MapGrpcService<GrpcLogApi>();
app.Run();
```

To keep the entries elsewhere, register your own `ILogRepository` instead.

## What the service accepts

An entry needs a non-zero GUID application id, a timestamp, a non-empty message and a level from `Trace` to `Critical`.
A trace id has at most 127 characters and a span id at most 63. Entries at level `None` are dropped. Any other invalid
entry fails the call with `InvalidArgument`. A stream is written in groups as it arrives and is not one transaction.

`GrpcLogApi` does not authenticate callers and trusts the application id they send. Require authorization where you map
it, and do not expose it to a network you do not trust.

## Works with

- `GoldBull.LogMgmt.Abstractions`: the contract and the gRPC stubs (installed with this package).
- `GoldBull.LogMgmt.PostgreSQL`: a ready-made store.
- `GoldBull.LogMgmt.Serilog`: the sending side, for applications that log with Serilog.

## Documentation

[LogMgmt guide: hosting the log service](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/logmgmt.md#3-hosting-the-log-service)
