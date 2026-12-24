# GoldBull.NetTiller.Management.Archive.PostgreSQL

A PostgreSQL store for the NetTiller configuration archive, so that several worker processes share one history.

The package is under construction: the store is not implemented yet.

## Install

```shell
dotnet add package GoldBull.NetTiller.Management.Archive.PostgreSQL
```

## You also need

- `GoldBull.NetTiller.Management.Archive` (installed as a dependency).
- A PostgreSQL database with the scripts of `database/postgresql/core` and then `database/postgresql/nettiller`.
