# GoldBull.Dashboards.Ui

The dashboard screens as a UI module for any shell: a list of dashboards and templates at `/dashboards` and a view with
stat, table, text and chart widgets. Widgets read through the registered data sources with the rights of the viewer. It
needs no workflow package and runs on the server and in the browser.

```csharp
services.AddDashboardsUi();
```

The host registers an `IDashboardCatalog` and at least one `IDataSource`.

## Install

```bash
dotnet add package GoldBull.Dashboards.Ui
```
