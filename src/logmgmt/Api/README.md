# GoldBull.LogMgmt.Api

REST routes that search and read LogMgmt log entries and manage legal holds, as a library for an ASP.NET Core host. Every request is restricted
to the applications the caller may read, redacted and recorded in a query audit before an entry is returned.

## Install

```bash
dotnet add package GoldBull.LogMgmt.Api
```

## Registration

The host brings its authentication and an `ILogQueryAuthorizer`, which says whose entries a caller may read; the routes
do not map without one. The stores come from `GoldBull.LogMgmt.PostgreSQL` or your own implementation.

```csharp
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
builder.Services.AddLogManagementPostgreSqlQuery();
builder.Services.AddAuthentication().AddJwtBearer();
builder.Services.AddScoped<ILogQueryAuthorizer, TeamLogQueryAuthorizer>();
builder.Services.AddLogMgmtApi(new LogMgmtApiOptions(), builder.Environment);

WebApplication app = builder.Build();
app.MapLogMgmtApi();
```

## Documentation

[Searching log entries](https://saileshbellamkonda.github.io/dotnet-projects/logmgmt/search.html): routes, policies,
redaction and its limits, paging and the query audit.
