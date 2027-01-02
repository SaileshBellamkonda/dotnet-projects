# GoldBull.LogMgmt.PostgreSQL

A PostgreSQL store for LogMgmt log entries: an `ILogRepository` that writes single entries with an `INSERT` and batches
with the binary `COPY` protocol, into a table partitioned by month.

## Install

```bash
dotnet add package GoldBull.LogMgmt.PostgreSQL
```

## Registration

Register an `NpgsqlDataSource`, then the store:

```csharp
using GoldBull.LogMgmt;
using Npgsql;

builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
builder.Services.AddLogManagementPostgreSqlInfrastructure();
```

When the data source is registered with a service key, pass it as `npgsqlDataSourceServiceKey`. The store is resolved
as `ILogRepository`.

To read entries, also register `builder.Services.AddLogManagementPostgreSqlQuery();`, which gives an
`ILogQueryRepository` and an `ILogQueryAuditStore`. It needs the `logging` schema at version 2. The stores do no
authorization or redaction; that is the caller's work.

## Database

PostgreSQL 16 or later. The package contains the schema scripts in its `database/postgresql/` folder. They are not
copied into your project. Take them from the package: a `.nupkg` is a zip file, and after a restore it is unpacked at

```text
~/.nuget/packages/goldbull.logmgmt.postgresql/<version>/database/postgresql/
```

(`dotnet nuget locals global-packages --list` shows the global packages folder.) From the version folder above, run
the scripts of `core/` first, as a superuser or as a role described in the database setup guide. With more than one
GoldBull store in a database, run the core scripts only once.

```bash
psql -X -v ON_ERROR_STOP=1 -f database/postgresql/core/00001-baseline.pgsql
psql -X -v ON_ERROR_STOP=1 -f database/postgresql/logging/00001-baseline.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/logging/00002-search.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/logging/00003-query-audit-truncate.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/logging/00004-retention.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/logging/00005-checkpoints.pgsql
```

The scripts create the `uuid-ossp` and `hstore` extensions. The application's role needs its own grants on the `logging`
schema. Partitions are monthly: the `logging` scripts create the previous, current and next three months. Schedule `CALL
logging.sp_ensure_partitions(1, 3);` monthly. The store also calls it once when a write finds no partition.

## Works with

- `GoldBull.LogMgmt.Abstractions`: `LogEntry` and `ILogRepository` (installed with this package).
- `GoldBull.LogMgmt.Grpc`: the log service that writes through this store.

## Documentation

- [Database setup](https://saileshbellamkonda.github.io/dotnet-projects/database-setup.html)
- [LogMgmt guide](https://saileshbellamkonda.github.io/dotnet-projects/logmgmt/index.html)
