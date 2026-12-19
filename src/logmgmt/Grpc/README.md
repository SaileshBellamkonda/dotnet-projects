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

A message, an exception or a property value over its bound is cut and ends with `…`; too many properties or a property key
that is too long is refused. An entry dated outside the stored months (by default the previous month to three months
ahead) fails `Write` with `InvalidArgument`; `Stream` skips it, ends with OK and reports it in the trailers
`x-logmgmt-rejected-entries` and `x-logmgmt-rejected-indexes`. The bounds and the window are the `LogMgmt:Grpc` options.

## Authorizing callers

Without an authorizer, `GrpcLogApi` accepts every caller and trusts the application id they send. To authorize, implement
`ILogCallAuthorizer`, register it and add the interceptor:

```csharp
builder.Services.AddLogCallAuthorization<ApiKeyAuthorizer>();
builder.Services.AddGrpc(options => options.Interceptors.Add<LogCallAuthorizationInterceptor>());
```

A refused caller gets `Unauthenticated`; an accepted one writes only under its own application id. If an authorizer is registered
and the interceptor is missing, every call is refused with `Unauthenticated`. Transport security and the authorizer
stay yours; do not expose the service to a network you do not trust.

## Works with

- `GoldBull.LogMgmt.Abstractions`: the contract and the gRPC stubs (installed with this package).
- `GoldBull.LogMgmt.PostgreSQL`: a ready-made store.
- `GoldBull.LogMgmt.Serilog`: the sending side, for applications that log with Serilog.

## Documentation

[LogMgmt guide: hosting the log service](https://saileshbellamkonda.github.io/dotnet-projects/logmgmt/index.html#3-hosting-the-log-service)
