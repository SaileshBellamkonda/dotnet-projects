# GoldBull.PostgreSQL

Small helpers over Npgsql: run a command in one call from a data source, a connection or a transaction, and hold
PostgreSQL advisory locks as disposable objects, so that a lock is released together with its scope.

## Install

```bash
dotnet add package GoldBull.PostgreSQL
```

## Usage

```csharp
using GoldBull.PostgreSQL;
using Npgsql;

await using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(connectionString);

long pending = await dataSource.ExecuteScalarAsync<long>(
    "SELECT count(*) FROM job WHERE state = @state",
    parameterConfigurator: parameters => parameters.AddWithValue("@state", "pending"));

await using AdvisoryLock? advisoryLock = await dataSource.TryAcquireAdvisoryLockAsync(42L);
if (advisoryLock is not null)
{
    await advisoryLock.ExecuteNonQueryAsync("UPDATE job SET state = 'running' WHERE state = 'pending'");
}
```

## What is there

- `ExecuteNonQueryAsync`, `ExecuteScalarAsync<T>`, `ExecuteReaderFirstAsync<T>` and `ExecuteReaderStreamAsync<T>`.
  The reader methods map each row through an `IPostgreSqlRecord`.
- `ExecuteBinaryImportAsync` on `NpgsqlDataSource` for `COPY` imports.
- `AcquireAdvisoryLockAsync` and `TryAcquireAdvisoryLockAsync`, with shared variants, keyed by one `long` or two `int`
  values.
- `AcquireAdvisoryTransactionLockAsync`, which returns an `AdvisoryTransactionLock` with `CommitAsync`,
  `RollbackAsync` and savepoints.

## What you also need

A PostgreSQL server. `Npgsql` is installed with this package.
