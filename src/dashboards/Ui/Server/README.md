# GoldBull.Dashboards.Ui.Server

The server half of the dashboard screens. It takes the user from the sign-in (the subject claim and its issuer), runs the
dashboard catalog in process and, for hosts that render in the browser, maps the endpoints the browser calls with the
sign-in cookie.

```csharp
builder.AddDashboardsServer();
builder.Services.AddPostgreSqlDashboardStore(/* ... */);

app.MapDashboardsEndpoints();   // only where the screens run in WebAssembly
```

In the browser project, call `AddDashboardsUi` and `AddDashboardsBrowserCatalog`.

## Install

```bash
dotnet add package GoldBull.Dashboards.Ui.Server
```
