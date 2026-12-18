# GoldBull.NetTiller.Leasing.PostgreSQL

A lease store that keeps NetTiller device session leases in a PostgreSQL database, so that
`NetTillerOptions.MaxConcurrentSessionsPerDevice` holds across several worker processes.

The package holds `PostgreSqlLeaseStore`, an `IDeviceLeaseStore`, and `UsePostgreSqlLeaseStore()`, the builder verb that
selects it.

## Install

```shell
dotnet add package GoldBull.NetTiller.Leasing.PostgreSQL
```

## Usage

Register an `NpgsqlDataSource` for the database, then select the store:

```csharp
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
builder.Services
    .AddNetTiller("NetTiller")
    .UsePostgreSqlLeaseStore();
```

For a data source registered with a service key, pass the key: `UsePostgreSqlLeaseStore("leases")`.

The store checks the version of its schema on first use. Until the database is ready, operations that change a device
fail and operations that only read run under the limit of their own process. A host that wants to fail its start instead
resolves `IDeviceLeaseStore` and calls `EnsureSchemaAsync` on the `PostgreSqlLeaseStore`.
The lease coordinator reports a missing or old schema only as `The lease store could not be reached, so no lease was
granted.`, and `EnsureSchemaAsync` shows the reason.

## You also need

- `GoldBull.NetTiller.Core` (installed as a dependency).
- A protocol package and a driver package to open sessions.
- A PostgreSQL 16 or later database on which the scripts of `database/postgresql/core/` and then
  `database/postgresql/nettiller/` have been run, in number order.
  A role that runs no scripts needs `USAGE` on the `nettiller` schema and `EXECUTE` on its routines:
  [database setup](https://saileshbellamkonda.github.io/dotnet-projects/database-setup.html#routine-privileges).

## Documentation

[Sessions and governance guide](https://saileshbellamkonda.github.io/dotnet-projects/nettiller/04e-sessions-leases-and-filters.html)
