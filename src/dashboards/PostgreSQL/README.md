# GoldBull.Dashboards.PostgreSQL

Keeps dashboards, their revisions, shares and the settings of each user in PostgreSQL. Every database routine checks the
user and roles it is given, so a dashboard that the user may not see is not found.

```csharp
services.AddNpgsqlDataSource(connectionString);
services.AddPostgreSqlDashboardStore(options => options.Tenant = "operations");
```

Run the `core` scripts and then the `dashboards` scripts of `database/postgresql`, which the package carries, before the
host starts.

## Install

```bash
dotnet add package GoldBull.Dashboards.PostgreSQL
```
