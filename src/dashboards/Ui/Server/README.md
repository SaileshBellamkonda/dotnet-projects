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

## Rate limiting

The dashboards limit no request rate; that is left to the host. To limit the browser endpoints, map them in a group that
carries the policy, with `AddRateLimiter` and `UseRateLimiter` set up as usual:

```csharp
app.MapGroup(string.Empty).RequireRateLimiting("dashboards").MapDashboardsEndpoints();
```

Screens that render on the server query their data sources inside the circuit, not through these endpoints. Limit those
reads where they arrive, such as at the workflow API.

## Install

```bash
dotnet add package GoldBull.Dashboards.Ui.Server
```
