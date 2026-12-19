# GoldBull.DTFx.Activities.Data

Lets a Durable Task Framework orchestration run SQL without writing its own activity: queries, non-queries and scalar
reads, with parameters, against any database that has an ADO.NET provider.

## Install

```bash
dotnet add package GoldBull.DTFx.Activities.Data
```

## Usage

```csharp
using System.Data.Common;
using GoldBull.DTFx.Activities.Data;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

// Register your ADO.NET provider under the name used in DatabaseOptions.ProviderName.
DbProviderFactories.RegisterFactory("Npgsql", NpgsqlFactory.Instance);

services.Configure<DatabaseOptions>(options =>
{
    options.ProviderName = "Npgsql";
    options.ConnectionString = connectionString;
    options.MaxRows = 1000;
});
services.AddDurableTaskWorker(worker => worker.AddDatabaseActivities());
```

Then, inside an orchestration:

```csharp
IDatabaseActivities database = context.CreateClient<IDatabaseActivities>();
var response = await database.ExecuteQueryV2Async(
        "SELECT id, name FROM customer WHERE region = @region",
        new Dictionary<string, object?> { ["region"] = "emea" })
    .ConfigureAwait(true);
```

The methods are `ExecuteQueryV2Async`, `ExecuteNonQueryV2Async` and `ExecuteScalarV2Async`. Each returns an
`ActivityResponse<T>` with a `Code`, an `Error` and the `Data`. Pass a key to `AddDatabaseActivities(serviceKey)` and
configure `DatabaseOptions` under the same name to serve more than one database; the client takes the same key.

The command text comes from the orchestration and is run as it is. Do not build it from untrusted input; use
parameters. A query result is stored in the orchestration history, so a query returns at most 10000 rows unless
`MaxRows` says otherwise; `null` removes the limit.

## What you also need

- `GoldBull.DTFx.Core` (installed with this package).
- An ADO.NET provider for your database, such as `Npgsql`.
- An `LLL.DurableTask` backend for the worker.

## Documentation

- [DTFx overview](https://saileshbellamkonda.github.io/dotnet-projects/dtfx/index.html)
- [Authoring guide](https://saileshbellamkonda.github.io/dotnet-projects/dtfx/authoring.html)
