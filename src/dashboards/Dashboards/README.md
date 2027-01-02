# GoldBull.Dashboards

The engine of the dashboards. It validates definitions against fixed limits and the viewer's data catalog, upgrades old
format versions, applies the sharing rules, serves the catalog over a store, plans and schedules widget queries and
caches results for one viewer. It runs in a server and in a browser.

```csharp
services.AddDashboards(options => options.ShareWithEveryoneRole = "dashboard-publisher");
services.AddDashboardCatalog();   // where the store is; needs IDashboardStore and IDashboardPrincipalProvider
```

## Install

```bash
dotnet add package GoldBull.Dashboards
```
