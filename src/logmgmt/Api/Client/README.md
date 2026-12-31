# GoldBull.LogMgmt.Api.Client

A typed client of the LogMgmt API: search and read stored log entries, and manage legal holds.

## Install

```bash
dotnet add package GoldBull.LogMgmt.Api.Client
```

## Registration

```csharp
builder.Services.AddLogMgmtApiClient(new Uri("https://logs.example.com"))
    .AddHttpMessageHandler<TokenHandler>();
```

Then resolve `ILogSearchApiClient`. The client attaches no credential of its own; add the handler that does.
Legal holds and partitions have a client of their own, `ILogHoldApiClient`, added with `AddLogMgmtHoldApiClient`.

## Documentation

[Searching log entries](https://saileshbellamkonda.github.io/dotnet-projects/logmgmt/search.html).
