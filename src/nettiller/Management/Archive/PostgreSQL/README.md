# GoldBull.NetTiller.Management.Archive.PostgreSQL

A PostgreSQL store for the NetTiller configuration archive, so that several worker processes share one history.

## Limits

- A device key holds at most 512 Unicode code points, and no value holds U+0000 or half of a surrogate pair. The store
  refuses such a call with an `ArgumentException`. Not every store of the archive refuses U+0000: the Git store keeps it.
- A capture time is kept to the microsecond, so that it can read back up to 0.9 microseconds earlier.

## Install

```shell
dotnet add package GoldBull.NetTiller.Management.Archive.PostgreSQL
```

## You also need

- `GoldBull.NetTiller.Management.Archive` (installed as a dependency).
- A PostgreSQL database with the scripts of `database/postgresql/core` and then `database/postgresql/nettiller`.

## Use

The host registers the `NpgsqlDataSource`.

```csharp
services.AddNetTiller().UsePostgreSqlArchive(maxVersionsPerDevice: 30);
```

- `dataSourceServiceKey` names a keyed data source; `configure` changes the `ConfigArchiveOptions`.
- `maxVersionsPerDevice` keeps that many newest versions of each source of a device, the running and the startup history
  apart. An add that stores a version removes the older ones. 0, the default, keeps all.
- The first call checks that the schema `nettiller` is at version 2 or later. A host that wants to fail its start calls
  `EnsureSchemaAsync` on the store.

## Grants

The scripts grant `EXECUTE` to nobody. Give the role of the application `USAGE` on the schema `nettiller` and `EXECUTE` on:

- `nettiller.get_version()`
- `nettiller.fn_add_config_version(TEXT, TEXT, TEXT, TEXT, TEXT, TEXT, BOOLEAN, TIMESTAMPTZ, TEXT)`
- `nettiller.fn_get_latest_config_version(TEXT, TEXT)`
- `nettiller.fn_get_config_version(BIGINT)`
- `nettiller.fn_list_config_versions(TEXT, TEXT, INTEGER)`
- `nettiller.fn_list_config_devices()`
- `nettiller.fn_purge_config_versions(TEXT, INTEGER)`, only when `maxVersionsPerDevice` is not 0

It needs no right on the tables. See the [database setup](https://saileshbellamkonda.github.io/dotnet-projects/database-setup.html#routine-privileges).
