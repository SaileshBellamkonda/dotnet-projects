# GoldBull.DataSources.Abstractions

The contract through which a product offers data to dashboards. A data source lists its scopes and the datasets the
current user may use, and answers flat queries with typed results. It uses base class library types only.

- `IDataSource` is registered per user (scoped), so it reads with that user's credential.
- A query has filters combined with AND. It cannot hold nested conditions or expressions.
- A result has a status. Only a successful result has columns and rows.
- A row link is relative to the application's base address; anything else is refused.

## Install

```bash
dotnet add package GoldBull.DataSources.Abstractions
```
