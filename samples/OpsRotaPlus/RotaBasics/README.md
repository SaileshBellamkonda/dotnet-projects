# RotaBasics

A console app on the libraries alone. It writes a small rota to PostgreSQL and asks who is on call, without a web host,
a workflow engine or a notification.

## What it shows

- A group of people, which is who the team is, and an assignment group, which is the queue that has the rota.
- Shifts with a priority: of the people on shift, those of the highest priority are on call.
- An override, which puts one person in the place of another for a while, and what cancelling it gives back.
- `IOpsRotaPlusDataOperations` and `IOpsRotaPlusOverrideStore`, registered by `AddOpsRotaPlusPostgreSQL`.

The people and their addresses are invented, and nothing is sent to them.

## How to run

With a container engine (Docker or a compatible one), from the root of the repository:

```bash
dotnet run --project samples/OpsRotaPlus/RotaBasics
```

The sample starts PostgreSQL in a container, applies the `core` and `opsrotaplus` schema scripts and removes the
container when it ends.

To use a database of your own instead, apply those scripts to it as [Database setup](../../../docs/guide/database-setup.md)
says, then name it. The sample runs no script against a database it is given, and each run adds a rota of its own.

```bash
export Sample__PostgreSql__ConnectionString="Host=localhost;Database=rota;Username=rota;Password=..."
dotnet run --project samples/OpsRotaPlus/RotaBasics
```

## What you see

The members of the group, then who is on call at five moments: during the day shift, while the override is in force,
after it ends, during the night shift, and at the overridden time once the override has been cancelled.

[The OpsRotaPlus guide](../../../docs/guide/opsrotaplus/index.md) describes the model.
