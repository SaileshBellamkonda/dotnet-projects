# GoldBull.NetTiller.Management.Archive.PostgreSQL

A PostgreSQL store for the NetTiller configuration archive, so that several worker processes share one history.

The package is under construction: the store is implemented, `UsePostgreSqlArchive` does not register it yet.

## Limits

- A device key holds at most 512 Unicode code points, and no value holds U+0000 or half of a surrogate pair. The store
  refuses such a call with an `ArgumentException`.
- A capture time is kept to the microsecond, so that it can read back up to 0.9 microseconds earlier.

## Install

```shell
dotnet add package GoldBull.NetTiller.Management.Archive.PostgreSQL
```

## You also need

- `GoldBull.NetTiller.Management.Archive` (installed as a dependency).
- A PostgreSQL database with the scripts of `database/postgresql/core` and then `database/postgresql/nettiller`.
