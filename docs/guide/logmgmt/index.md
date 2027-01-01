# LogMgmt: central log storage

LogMgmt collects log entries from applications over gRPC and stores them in PostgreSQL. Its typical use is an audit trail:
an application marks the entries of the actions it has to account for, sends those to one log service, and the service
writes them to a database that is kept apart from the ordinary console and file logs. A REST API searches and reads what was
stored: [Searching log entries](search.md).

- [1. Packages](#1-packages)
- [2. The database](#2-the-database)
- [3. Hosting the log service](#3-hosting-the-log-service)
- [4. Sending logs with Serilog](#4-sending-logs-with-serilog)
- [5. Sample](#5-sample)
- [6. Limits](#6-limits)

## 1. Packages

The package ids are `GoldBull.LogMgmt.<Component>`; the public types are in the namespace `GoldBull.LogMgmt`, and the
generated gRPC messages and stubs in `GoldBull.Core.Logging`. Where the packages come from: [Getting started](../getting-started.md).

| Package | Holds |
|---|---|
| `GoldBull.LogMgmt.Abstractions` | The `LogEntry` record, the `ILogRepository` contract, and the protobuf messages with the client and server stubs of the `Log` service |
| `GoldBull.LogMgmt.Grpc` | `GrpcLogApi`, the server side of the `Log` service |
| `GoldBull.LogMgmt.PostgreSQL` | An `ILogRepository` that writes to PostgreSQL |
| `GoldBull.LogMgmt.Serilog` | A Serilog batching sink that sends log events to the `Log` service |
| `GoldBull.LogMgmt.Api` | REST routes that search and read the stored entries: [Searching log entries](search.md) |
| `GoldBull.LogMgmt.Api.Client` | A typed client of those routes |
| `GoldBull.LogMgmt.Ui` | A Blazor screen that searches through those routes: [The search screen](search-screen.md) |

The service host needs the `Grpc` package, the `Grpc.AspNetCore` package of gRPC for .NET and a store (the `PostgreSQL`
package or your own). A sending application needs
the `Serilog` package, and `GoldBull.Logging.Abstractions` to mark audit entries.

`GoldBull.LogMgmt.Abstractions` brings `Google.Protobuf` and `Grpc.Core.Api`, and no gRPC client. A project that creates
a channel itself needs `Grpc.Net.Client`, and one that reads a stream with `ReadAllAsync` needs `Grpc.Net.Common`:
reference them where no other package brings them (the `Serilog` package brings both).

## 2. The database

The PostgreSQL store needs the `core` and `logging` schema scripts before the service starts to write: see
[Database setup](../database-setup.md) for the scripts, their order and the extensions they need.

## 3. Hosting the log service

The service is an ordinary ASP.NET Core gRPC service, so the host references `Grpc.AspNetCore`. Register an `NpgsqlDataSource`, the store and gRPC, and map
`GrpcLogApi`:

```csharp
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
builder.Services.AddLogManagementPostgreSqlInfrastructure();
builder.Services.AddGrpc();

WebApplication app = builder.Build();
app.MapGrpcService<GrpcLogApi>();
```

When the data source is registered with a service key, name the key:

```csharp
builder.Services.AddKeyedSingleton("logs", (_, _) => NpgsqlDataSource.Create(connectionString));
builder.Services.AddLogManagementPostgreSqlInfrastructure(npgsqlDataSourceServiceKey: "logs");
```

`AddLogManagementPostgreSqlInfrastructure` also takes a `serviceKey`, which registers the repository itself under that
key for code that resolves it so. `GrpcLogApi` asks for the repository without a key.

The service has two calls:

| Call | Takes | Behaviour |
|---|---|---|
| `Write` | one entry | Stores the entry |
| `Stream` | a stream of entries | Stores the entries, in groups, as they arrive |

An entry needs an application id (a GUID other than the zero GUID), a timestamp, a message that is not empty and a level
from `Trace` to `Critical`. A trace id has at most 127 characters and a span id at most 63. An entry with the level `None`
is accepted and dropped. Any other invalid entry fails the call with `InvalidArgument`; on `Stream` the message gives the
position of the entry, and the entries before it are stored. An entry dated outside the window of the stored months is not
an invalid entry: see [Limits](#6-limits).

**Authorizing callers.** Implement `ILogCallAuthorizer` (`ValueTask<LogCallIdentity?> AuthorizeAsync(ServerCallContext)`),
register it, and add the interceptor to the gRPC pipeline yourself, because the host owns `AddGrpc`:

```csharp
builder.Services.AddLogCallAuthorization<ApiKeyAuthorizer>();
builder.Services.AddGrpc(options => options.Interceptors.Add<LogCallAuthorizationInterceptor>());
```

The authorizer is a singleton and runs once per call, not per streamed entry. It returns the `LogCallIdentity` (an
application id) of an accepted caller, or `null` to refuse it with `Unauthenticated`. With an identity, the service stores
every entry under that application id and refuses an entry that names another with `PermissionDenied`. A host with no
authorizer accepts every caller and trusts the application id of each entry; the first such call logs one warning, unless
`AllowAnonymous` is `true` (for a host on a trusted network). A host that registers an authorizer and leaves out the
interceptor has every call refused with `Unauthenticated`. The `x-api-key` composition of the sample, which compares a
request header with a configured key and answers with the application id of the sample, is in `samples/Web/GrpcTest`.

**Bounds.** The options are bound from the `LogMgmt:Grpc` section of the configuration, or set in code with
`AddGrpcLogApiOptions`. A bound that is zero or negative, or a negative month count, fails when the service is created.

| Key | Default | Meaning |
|---|---|---|
| `MaximumMessageLength` | 32768 | Characters of a message that are stored |
| `MaximumExceptionLength` | 65536 | Characters of an exception text that are stored |
| `MaximumPropertyValueLength` | 4096 | Characters of a property value that are stored |
| `MaximumPropertyCount` | 64 | Properties an entry may carry |
| `MaximumPropertyKeyLength` | 128 | Characters of a property key |
| `TimestampMonthsBack` | 1 | Months before the current UTC month an entry may be dated (`null`: no check on this side) |
| `TimestampMonthsAhead` | 3 | Months after the current UTC month an entry may be dated (`null`: no check on this side) |
| `AllowAnonymous` | `false` | Accept calls with no identity without the warning |

A message, an exception or a property value over its bound is **truncated**: it is cut to the bound minus one character and
ends with `…`, so it is never longer than the bound. An entry with too many properties or a property key that is too long
is **rejected** with `InvalidArgument`, because a cut key could collide with another key.

### Your own store

`GrpcLogApi` writes through `ILogRepository`, which has one `WriteAsync` for a single `LogEntry` and one for a list.
Register your implementation instead of calling `AddLogManagementPostgreSqlInfrastructure` to keep the entries elsewhere.

### Metrics, traces and health

`GrpcLogApi` records on the meter and the activity source `GoldBull.LogMgmt` (`LogMgmtTelemetry.METER_NAME` and
`ACTIVITY_SOURCE_NAME`). Subscribe to them in the host with `AddMeter` and `AddSource`.

| Instrument | Type | Tag | Records |
|---|---|---|---|
| `logmgmt.ingest.entries` | counter | `logmgmt.outcome` | entries by outcome |
| `logmgmt.ingest.requests` | counter | `logmgmt.rpc` | calls, failed ones included |
| `logmgmt.ingest.duration` | histogram, ms | `logmgmt.rpc` | duration of a call |

`logmgmt.rpc` is `write` or `stream`, and each call is a span named `logmgmt.ingest.write` or `logmgmt.ingest.stream`,
with the status error when the call fails. `logmgmt.outcome` is one of:

- `accepted`: the store wrote the entry.
- `rejected_invalid`: the service refused the entry as invalid, or `Stream` skipped it as dated outside the window.
- `failed_storage`: the store failed. Every entry of the group being written counts.

Entries with the level `None` are not counted, and neither are entries of a write that the caller cancelled. The
application id is chosen by the caller, so it is never a tag.

The store has an opt-in health check, which `AddLogManagementPostgreSqlInfrastructure` does not add:

```csharp
builder.Services.AddHealthChecks().AddLogMgmtHealthChecks("logging-database");
```

What it reports: [Database setup](../database-setup.md#schema-health-checks). A gRPC health endpoint (`grpc.health.v1`) is
the host's to add. No package for it ships here.

## 4. Sending logs with Serilog

Register the gRPC client of the service and the sink, then put the sink behind Serilog's batching. The argument of
`AddGrpcLogClientSerilogSink` is the application id that every entry of this application carries.

```csharp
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

`AddSerilog` comes from the `Serilog.Extensions.Hosting` package and the console sink from `Serilog.Sinks.Console`.

The filter keeps everything but the audit entries away from the service. Keep a filter on the sink in any case: the gRPC
client that sends the entries logs too, and without one its entries are sent as well, which creates more of them.

Mark the entries of an audited action with the `AuditScope` extension of `GoldBull.Logging.Abstractions`
(see [Logging](../logging.md)); everything logged inside the scope carries `Audit = true`:

```csharp
using (logger.AuditScope())
{
    logger.LogInformation("User {UserId} changed the escalation policy {PolicyId}", userId, policyId);
}
```

`AddGrpcLogClientSerilogSink` takes two optional service keys: `sinkServiceKey` registers the sink under that key, and
`grpcLogClientServiceKey` makes it use the `Log.LogClient` registered under that key, which you register yourself.

## 5. Sample

Small samples, one topic each and with a README, are in `samples/LogMgmt/` of the repository.

`samples/Web/GrpcTest` is one
program that hosts the service, sends its own audit entries to it and serves the [search routes](search.md). It authorizes the calls with an `x-api-key` header
(see [section 3](#3-hosting-the-log-service)).

## 6. Limits

- **Old entries** are removed a month at a time, see [retention and legal holds](retention.md).
- **Tampering** with stored entries can be detected with [signed checkpoints](checkpoints.md).
- **Export** of what arrived in a time window to an OTLP receiver, see [export](export.md).
- 🔒 **Authorization is the host's duty.** Without an authorizer ([section 3](#3-hosting-the-log-service)) `GrpcLogApi`
  accepts every caller and trusts the application id it sends. The seam gives you the check per call and the application id of
  the caller; transport security (TLS) and the authorizer itself, including where its keys live, stay yours. Do not expose
  the service to a network you do not trust.
- ⚠️ **A stream is not one transaction.** When a call fails, some of its entries can be stored already. Serilog sends the
  failed batch again, so entries can be stored twice.
- **Timestamps.** The PostgreSQL store holds an entry only in a month that has a partition. It creates missing partitions
  from the previous month to three months ahead (UTC) ([log partitions](../database-setup.md#log-partitions)). The service
  checks that window itself: it runs from the first instant of the month `TimestampMonthsBack` back up to the end of the
  month `TimestampMonthsAhead` ahead. `Write` fails with `InvalidArgument` for an entry outside it. `Stream` skips the entry,
  stores the others and still ends with OK; it reports the skipped ones in the response trailers
  `x-logmgmt-rejected-entries` (the count) and `x-logmgmt-rejected-indexes` (the zero-based positions of the first 20), and
  logs one warning per call. Because the call succeeds, the Serilog sink does not send a skipped entry again and does not
  read the trailers, so a sender that must know reads them from its own call. A store without partitions sets a month count
  to `null` to switch that side off.
- **One bad event fails its batch.** The sink does not check what it sends and treats a refusal like any other failure:
  Serilog sends the same batch again until its retry time limit and then drops it. The service refuses an event whose
  rendered message is empty, and every event of an application id that is not a GUID. The events before the refused one
  are stored again on every attempt, and the refused one and those after it are not stored.
- ⚠️ **Delivery is not guaranteed.** The batching sink holds events in memory: they are lost when the process ends before
  they are sent, and Serilog drops events when its queue is full or its retries run out. Flush Serilog before the
  application stops, while the service can still be reached.
- **Values are text.** A text or character property arrives as it is (`u-1`); every other property arrives as Serilog
  renders it, so a list or an object keeps the Serilog notation, quotes included. The message is rendered by Serilog too,
  where a text value keeps its double quotes unless the template says `{UserId:l}`. Both are formatted with the invariant
  culture, not that of the sending thread (see [Logging](../logging.md) for localized messages).
