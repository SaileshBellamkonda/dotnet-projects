# Dashboards internals

How the dashboards are put together, for contributors. How to use and host them is in
[the dashboards guide](../guide/dashboards/index.md).

## Projects

| Project | Holds | Runs |
|---|---|---|
| `DataSources.Abstractions` (`src/foundation/DataSources`) | `IDataSource` and its data types, base class library only | server and browser |
| `Dashboards.Abstractions` | the definition format, the catalog, store and authorizer contracts | server and browser |
| `Dashboards` | validation, upgrades, sharing rules, query planning, refresh scheduling, the cache | server and browser |
| `Dashboards.PostgreSQL` | the store | server |
| `Dashboards.Ui` | the screens as a UI module | server and browser |
| `Dashboards.Ui.Server` | the signed-in user, the catalog in process, the browser endpoints | server |
| `Workflow.Ui.Dashboards` (`src/workflow/Ui/Dashboards`) | the workflow data source | server and browser |

The dashboard product reaches no other product: the workflow data source is a project of the workflow product that
references `DataSources.Abstractions`, and a host puts the two together. What each project may reference is in
[Blazor UI layering](architecture.md#blazor-ui-layering).

## Data sources and rights

- A dashboard stores what to ask for, never an answer. A data source reads with the viewer's own credential, so sharing a
  dashboard changes who sees its definition and nothing else. Do not add a source that reads with a service credential.
- A definition that comes from the store is input: another person wrote it. The validator checks it as a whole, and a
  source checks the scope and filters of each query.
- Results stay in `ViewerResultCache`, scoped to one circuit or browser tab and cleared when the sign-in changes. Nothing
  persists them.

## Who may do what

The store routines take the tenant, the user and the roles, and each one checks the right itself. A dashboard the user
may not use is reported as not found. `IDashboardAuthorizer` runs before the store and can only refuse more. No method of
`IDashboardCatalog` takes a user: it comes from `IDashboardPrincipalProvider`.

The store adds no auditing beyond what the database already does: the audit columns, the row-access records of
`core.sp_record_row_access_set` on reads, and the kept revisions of a definition.

## Browser endpoints

`MapDashboardsEndpoints` maps the catalog for screens that run in WebAssembly. Each endpoint answers `no-store`, gives
its own `401` and `403` instead of a redirect or a status page, requires the anti-forgery header of the shell and refuses
a request from another site.

## Tests

| Project | Covers | Needs |
|---|---|---|
| `test/foundation/DataSources`, `test/dashboards/Abstractions`, `Dashboards`, `Ui`, `Ui/Server` | data types, format, engine, screens and endpoints | nothing |
| `test/dashboards/PostgreSQL` | schema, routines and store | a Docker engine |
| `test/samples/Ui/DashboardHost` | the screens in a real browser, with accessibility and security journeys | Chrome; Docker for the security journeys |

The test cases are in `docs/dev/dashboards/test-cases/` and listed in the
[documentation index](../README.md#dashboards-test-cases).
