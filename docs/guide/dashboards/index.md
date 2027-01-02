# Dashboards

A UI module for the [UI shell](../ui/shell.md) with which signed-in users build dashboards, keep them and share them.
A widget shows data from a data source that the host registers, read with the rights of the person looking. The
dashboards need no workflow package; the workflow data source is one source among any you write.

## Packages

| Package | What it holds |
|---|---|
| `GoldBull.Dashboards.Ui` | The screens: list, view and edit |
| `GoldBull.Dashboards.Ui.Server` | The signed-in user, the catalog in the server, the endpoints for WebAssembly |
| `GoldBull.Dashboards.PostgreSQL` | The store: dashboards, revisions, shares and user settings |
| `GoldBull.Dashboards` | Validation, sharing rules, query planning and caching |
| `GoldBull.Dashboards.Abstractions` | The dashboard definition, `IDashboardCatalog`, `IDashboardStore`, `IDashboardAuthorizer` |
| `GoldBull.DataSources.Abstractions` | `IDataSource`, the contract of a data source |
| `GoldBull.Workflow.Ui.Dashboards` | The workflow data source and the workflow overview template |

## Using the dashboards

The list at `/dashboards` shows favourites, your own dashboards, those shared with you and the templates of the data
sources. From there you create a dashboard, open one, copy one or mark it as a favourite. Editing, sharing and deleting
are offered where you may do them.

### Viewing

Pick a time range and how often the widgets refresh, or refresh them at once. Where a data source has several scopes,
such as the task hubs of the workflow source, you also pick the scope for the widgets that fix none. Refreshing pauses
while the browser tab is hidden.

A widget that cannot show data says why: you may not read it, you have to sign in again, or the source is unavailable.
It does not keep showing what it showed before.

A query's time window ends on a whole refresh interval, so that refreshes within one interval can share an answer.
Something created a few seconds ago shows after a later refresh.

### Building

Editing works with forms and buttons, without dragging. A widget has a data source, a dataset, a visualization, filters,
a title, a width of 1 to 12 columns and a height. A text widget holds plain text and reads no data. Which visualizations
are offered follows from the shape of the dataset:

| Shape of the dataset | Visualizations |
|---|---|
| One value | Number |
| Values over time | Lines over time, table |
| Values by category | Bars, number, table |
| Rows | Table |

A save is refused if the dashboard changed since you opened it. You then reload, or save your work as a copy.

### Sharing

The owner or an administrator shares a dashboard with roles, to view or to edit. The share dialog can also share it with
everyone who is signed in, to view, for a person who has the role that `ShareWithEveryoneRole` names. Single users cannot
be named in a share.

> [!IMPORTANT]
> A share gives the dashboard definition to everyone it names: titles, descriptions, texts and filter values. A filter
> on a workflow name or a customer number reaches every viewer of the dashboard, also one who may not read that data.
> Data is still read with each viewer's own rights. The share dialog lists the values before you save.

A dashboard that you may not see is answered as if it did not exist.

## Hosting

The host is a [UI shell](../ui/shell.md) application with sign-in. The server project registers the screens, the
catalog, a store and the data sources:

```csharp
builder.Services.AddUiShell(static options => options.StartPage = "dashboards");
builder.AddUiShellServer("Authentication");

builder.AddDashboardsServer(static options =>
{
    options.ShareWithEveryoneRole = "dashboard-publisher";
    options.AdministratorRole = "dashboard-admin";
});
builder.Services.AddNpgsqlDataSource(connectionString);
builder.Services.AddPostgreSqlDashboardStore(static options => options.Tenant = "operations");
builder.Services.AddDashboardsUi();
builder.Services.AddScoped<IDataSource, TicketDataSource>();

WebApplication app = builder.Build();
app.Services.VerifyUiHost();
app.MapUiShellServer<ShellDocument>();
app.MapDashboardsEndpoints(); // only where the screens run in WebAssembly
```

For the [WebAssembly render mode](../ui/webassembly.md), the browser project adds the same screens, a catalog that calls
the server with the sign-in cookie, and the data sources:

```csharp
builder.Services.AddDashboardsUi();
builder.Services.AddDashboardsBrowserCatalog();
builder.Services.AddScoped<IDataSource, TicketDataSource>();
```

Run the `core` and then the `dashboards` database scripts before the host starts
([Database setup](../database-setup.md)).

### Users and rights

- A user is the `sub` claim of the sign-in together with its issuer. A sign-in without that claim cannot use the
  dashboards.
- Roles come from the role claim of the sign-in. A person with `AdministratorRole` may view, change, share and delete
  every dashboard of the tenant.
- The owner may do everything with a dashboard. A role with the edit share may change it, but not share or delete it.
- To restrict more, register your own `IDashboardAuthorizer`. It can only take rights away: the store checks the user
  and roles again in the database.
- `Tenant` separates the dashboards of hosts that use one database.

### Rate limiting

The dashboards limit no request rate; that is left to the host. To limit the browser endpoints, map them in a group that
carries the policy, with `AddRateLimiter` and `UseRateLimiter` set up as usual:

```csharp
app.MapGroup(string.Empty).RequireRateLimiting("dashboards").MapDashboardsEndpoints();
```

Screens that render on the server query their data sources inside the circuit, not through these endpoints. Limit those
reads where they arrive, such as at the workflow API.

## The workflow data source

Register it beside the [Workflow screens](../ui/workflow-screens.md), which hold the address of the workflow API and the
user's token:

```csharp
builder.Services.AddWorkflowUi(builder.Configuration);
builder.Services.AddWorkflowDashboards();
```

A scope is a task hub. The source offers these datasets, each only where the hub has the feature and the user has the
permission:

| Dataset | Permission of the user |
|---|---|
| Instances by status | `workflow.workflows.list` |
| Created and finished over time | `workflow.workflows.list` |
| Instances | `workflow.workflows.list` |
| Recent runs of one workflow | `workflow.workflows.list` and `workflow.workflows.read` |
| Workers | `workflow.workers.read` |

The sign-in also needs `workflow.discovery.read`, and `workflow.hubs.list` to offer more than the default hub
([Authorization model](../workflow/rest-api-and-clients-planes-and-authorization.md#3-authorization-model)). Every read
goes through the workflow API with the signed-in user's token, so the API decides what a widget shows.

### Restricting hubs and workflow names

What a viewer must not see is restricted at the workflow API, not on the dashboard. Where the API limits callers to
workflow names, do both of these:

- Give the API a name authorizer, such as `AddWorkflowNameClaimAuthorizer`.
- Issue the `workflow_hub` claim to every user. Name patterns say nothing about hubs, so a user without the claim can
  address every hub.

[Deployment of a restriction](../workflow/rest-api-and-clients.md#deployment-of-a-restriction) has the order of an
upgrade and the other limits.

## Writing a data source

A data source implements `IDataSource`. It lists its scopes (none, if it has no such choice), declares the datasets the
current user may use and answers queries for them.

```csharp
internal sealed class TicketDataSource(ITicketService tickets, TimeProvider time) : IDataSource
{
    private static readonly DatasetDescriptor _byState = new()
    {
        Id = "tickets.byState",
        Title = "Tickets by state",
        Shape = DataShape.Categories,
        Fields =
        [
            new() { Name = "state", Title = "State", Type = DataValueType.Text, Role = DataFieldRole.Dimension },
            new() { Name = "count", Title = "Tickets", Type = DataValueType.Integer, Role = DataFieldRole.Measure },
        ],
        Measures = ["count"],
        MaximumRows = 10,
        MinimumRefreshInterval = TimeSpan.FromMinutes(1),
    };

    public string Id => "tickets";

    public string DisplayName => "Tickets";

    public ValueTask<IReadOnlyList<DataScope>> ListScopesAsync(CancellationToken cancellationToken = default)
        => ValueTask.FromResult<IReadOnlyList<DataScope>>([]);

    public ValueTask<DataCatalog> GetCatalogAsync(string? scope, CancellationToken cancellationToken = default)
        => ValueTask.FromResult(new DataCatalog { Datasets = [_byState] });

    public async ValueTask<DataResult> QueryAsync(DataQuery query, CancellationToken cancellationToken = default)
    {
        if (query.Dataset != _byState.Id)
        {
            return DataResult.Failure(DataStatus.NotFound, time.GetUtcNow());
        }

        // The service reads with the signed-in user's credential, and returns null where it refuses the read.
        IReadOnlyDictionary<string, long>? counts = await tickets.CountByStateAsync(cancellationToken).ConfigureAwait(false);
        if (counts is null)
        {
            return DataResult.Failure(DataStatus.Forbidden, time.GetUtcNow());
        }

        DataRow[] rows = [.. counts.Select(static entry => new DataRow([DataValue.FromText(entry.Key), DataValue.FromInteger(entry.Value)]))];

        return DataResult.Success(_byState.Fields, rows, time.GetUtcNow());
    }
}
```

Keep to these rules:

- Register the source as scoped, so that it acts for one user, and read with that user's credential. The dashboards
  check who may see a dashboard, not who may see your data.
- Treat scopes, filters and every other part of a query as input. It comes from a stored definition that another person
  may have written.
- Declare only what the current user may use, and answer `Forbidden` for the rest.
- Report a failure through the status of the result. Only a successful result has rows.
- A link of a row is relative to the application's base address. Other links are refused.
- Declare a `MinimumRefreshInterval` that the system behind the source can bear.

A catalog can also offer templates, each a dashboard definition as JSON, which the list shows under Templates.

## Limits

| What | Limit |
|---|---|
| Size of a definition | 256 KiB |
| Widgets of a dashboard | 24 |
| Title, description | 200 and 2,000 characters |
| Text of a text widget | 4,000 characters |
| Filters of a widget, values of a filter | 20 and 50 |
| Automatic refresh | off, or 30 seconds to 1 day |
| Rows of a table widget | 50 |
| Shares of a dashboard | 50 |
| Kept revisions | 20, configurable from 1 to 1,000 with `KeptRevisions` |
| Queries at a time on one page | 4 |

A definition over a limit is refused as a whole. A source that fails or throttles is asked less often. Results are
cached in memory for the one viewer only, and are not stored.
