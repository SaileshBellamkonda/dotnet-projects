# GoldBull.OpsRotaPlus.PostgreSQL

The PostgreSQL store for OpsRotaPlus. It implements `IOpsRotaPlusDataOperations`: create, read, update and remove users,
groups, assignment groups, shift rosters, escalation matrices and automation rules.

## Install

```bash
dotnet add package GoldBull.OpsRotaPlus.PostgreSQL
```

## Registration and use

```csharp
using GoldBull.OpsRotaPlus;
using GoldBull.OpsRotaPlus.Store;
using Npgsql;

builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
builder.Services.AddOpsRotaPlusPostgreSQL();

// In a service that receives IOpsRotaPlusDataOperations as "data":
Guid userId = await data.CreateUserAsync(new UserCreateRequest { UserId = "ada", Email = "ada@example.com" });
Guid groupId = await data.CreateGroupAsync(new GroupCreateRequest { Name = "Network on-call" });
await data.AddUserToGroupAsync(userId, groupId);
```

`GetActiveAutomationRulesCachedAsync` caches the rules for 30 minutes. Changes made through the same instance clear the
cache, changes made elsewhere do not.

The queries that list all active rows return at most 100,000 rows and throw `InvalidOperationException` beyond that. Set
another bound with `AddOpsRotaPlusPostgreSQL(configure: options => options.MaxActiveRows = 500)`.

## Database

PostgreSQL 16 or later. The package contains the schema scripts in its `database/postgresql/` folder. They are not
copied into your project. Take them from the package: a `.nupkg` is a zip file, and after a restore it is unpacked at

```text
~/.nuget/packages/goldbull.opsrotaplus.postgresql/<version>/database/postgresql/
```

(`dotnet nuget locals global-packages --list` shows the global packages folder.) From the version folder above, run
the scripts of `core/` first, as a superuser or as a role described in the database setup guide. With more than one
GoldBull store in a database, run the core scripts only once.

```bash
psql -X -v ON_ERROR_STOP=1 -f database/postgresql/core/00001-baseline.pgsql
psql -X -v ON_ERROR_STOP=1 -f database/postgresql/opsrotaplus/00001-baseline.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/opsrotaplus/00002-alerts.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/opsrotaplus/00003-acknowledge.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/opsrotaplus/00004-console.pgsql
```

The scripts create the `uuid-ossp` and `btree_gist` extensions. The application's role needs grants on the tables, which
the guide lists.

## Works with

- `GoldBull.OpsRotaPlus.Abstractions`: the contract and the records (installed with this package).
- The `GoldBull.OpsRotaPlus.Notifications.*` packages, to alert the people the rota names.

## Documentation

- [OpsRotaPlus guide](https://saileshbellamkonda.github.io/dotnet-projects/opsrotaplus/index.html)
- [Database setup](https://saileshbellamkonda.github.io/dotnet-projects/database-setup.html)
