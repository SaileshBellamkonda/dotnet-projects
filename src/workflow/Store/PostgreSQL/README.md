# GoldBull.Workflow.Store.PostgreSQL

The PostgreSQL storage for the GoldBull workflow engine: history, instance and entity state, work queues and leases,
approvals, schedules, logs and the worker registry, written directly to your database. It also has a store for API keys.

## Step limits and fairness

🧪 Step limits, priority and fairness are experimental on this store: their behaviour, database routines and performance
may change in a minor release. Step claims are slower than before the feature, even when none of it is used.

## Install

```bash
dotnet add package GoldBull.Workflow.Store.PostgreSQL
```

## Registration

```csharp
using GoldBull.Workflow.Store;
using Npgsql;

builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
builder.Services.AddPostgreSqlWorkflowStore(options => options.HubName = "default");
```

A task hub keeps one set of workflows apart from another in the same database. A worker creates its hub when it starts.
For several hubs, pass `serviceKey` (and `npgsqlDataSourceServiceKey` for keyed data sources).

`AddPostgreSqlApiKeyStore` adds API keys for `GoldBull.Workflow.Api`. It needs a `Pepper` of at least 32 random bytes in
base64 and a platform with HMAC-SHA3-256 (Linux with OpenSSL 1.1.1 or later, or Windows 11 24H2 / Server 2025).

## Database

PostgreSQL 16 or later. The package contains the schema scripts in its `database/postgresql/` folder. They are not
copied into your project. Take them from the package: a `.nupkg` is a zip file, and after a restore it is unpacked at

```text
~/.nuget/packages/goldbull.workflow.store.postgresql/<version>/database/postgresql/
```

(`dotnet nuget locals global-packages --list` shows the global packages folder.) From the version folder above, run
the scripts of `core/` first, as a superuser or as a role described in the database setup guide. With more than one
GoldBull store in a database, run the core scripts only once.

```bash
psql -X -v ON_ERROR_STOP=1 -f database/postgresql/core/00001-baseline.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/workflow/00001-baseline.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/workflow/00002-signals-after-commit.pgsql
```

The store sends its notifications after the commit of a write. This needs workflow script `00002-signals-after-commit.pgsql`
(schema version 2): run it before you deploy this version, because the store refuses to start on an older schema when
the host starts. A signal that has not been sent when the process ends is lost, so a watcher that must not miss a change
also reads on a timer. A store of an older version still works against the upgraded schema, and its commits still queue
the signals inside the transaction.

Upgrade a database by running the scripts numbered above its schema version, as
[Database setup](https://saileshbellamkonda.github.io/dotnet-projects/database-setup.html#upgrading) describes. The application's role needs grants,
and partition clean-up needs a more privileged role: the guide describes both.

## Works with

- `GoldBull.Workflow` (worker and client) and `GoldBull.Workflow.Api` (REST API).

## Documentation

[Database setup](https://saileshbellamkonda.github.io/dotnet-projects/database-setup.html)
