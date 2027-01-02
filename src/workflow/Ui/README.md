# GoldBull.Workflow.Ui

The screens of the GoldBull workflow product for Blazor, as a UI module that any shell can host: a dashboard,
instances, one instance with its run graph, step panel, overview, timeline, history, pending waits and logs, the recent
runs of a workflow, starting a workflow, entities and entity cleanup, schedules, workers, limits and fairness, and administration of task
hubs, API keys and maintenance. The pages are routed below `<base>/hubs/{hub}` (the administration pages at `<base>/admin/...`),
where the base is `WorkflowUi:BasePath`, empty by default. Components
take their colours and fonts from the host. They are built on [Lumeo](https://www.nuget.org/packages/Lumeo) (with
`Lumeo.Charts` and `Lumeo.Flow`), which comes with the package.

## What the screens do

- Logs are shown for an execution and for one of its steps, where the API reports `workflow.logs` and the user holds
  `workflow.logs.read`, which reading workflows does not include. A running one can be followed. Logs are kept per
  execution, so a rewound or re-run instance offers those of the earlier executions.
- Lists keep their filters in the query of the address, so a reload or a shared link keeps them. Times in the query are
  UTC; the time inputs take the user's local time.
- A control shows only where the API reports its feature and the user holds its permission: order and completion times,
  terminating, suspending and resuming several instances, the activity trend, restart, pending waits, definitions, entity
  signal and call, entity totals, workers and administration.
- Where the API lists definitions, a workflow can be picked and its input entered in a form made from its input schema;
  a schema the form does not support is edited as JSON.
- Schedules are listed and opened where the API reports `workflow.schedules` and the user holds
  `workflow.schedules.read`; creating, editing, pausing, resuming, triggering, backfilling and deleting need `workflow.schedules.manage`.
- Limits and fairness are shown where the API reports `workflow.limits` and the user holds `workflow.limits.read`;
  changing a limit, the fairness settings or the weight and cap of a key needs `workflow.limits.manage`. Weights share
  step starts, not running time; the running cap limits how many worker slots a tenant holds.
- A step shows the limit and fairness key it was scheduled with. The start form and the schedule dialog take a fairness
  key only where the API reports `workflow.fairnessKey`.
- Calling an entity needs both `workflow.entities.signal` and `workflow.workflows.create`.
- The administration screens need the API to map its admin routes and a user whose token carries `workflow.admin`, so
  add it to `WorkflowApi:Scopes` where the identity provider issues scopes. Deleting a hub, revoking a key and running
  maintenance take typing a name. A new key is shown once and kept nowhere.
- The filters of the instances can be saved under a name, apart per user and task hub. They, the order of the instance
  list and the live-updates choice are kept in the preferences store: the browser's local storage, unless the host
  registers its own `IUiPreferenceStore`.
- Hidden instances, sub-workflows by default, are left out of the screens. The instance list can show them, and the start
  page can start one, where the API reports `workflow.hidden`.
- The graph of a run can be saved as SVG (names and states) and its history as JSON, with every payload the user can
  read.
- Payloads are shown as a tree, and as a table or as a schema where their shape allows.
- The module lists commands in `UiModule.Commands` for a shell that has a command palette; a shell without one ignores
  them.
- An approval inbox is a separate package, `GoldBull.Workflow.Ui.Approvals`: a host adds it with
  `AddWorkflowApprovalsUi()` after `AddWorkflowUi`, where the API serves approvals.
- The task hub is in the address, `<base>/hubs/{hub}/...`; `<base>` and `<base>/hubs` lead to the hub the user last used,
  else the configured one. The administration pages, which have no hub in their address, use the selected hub, else the
  last one used, else the configured one. The hub switcher in the header (`WorkflowHubSwitcher`) chooses the hub when the
  API lists more than one for the user and the token carries `workflow.hubs.list`; the module puts it into the shell's
  header, and a host without the shell places `<WorkflowHubSwitcher />` in its own layout.
- `<base>/hubs/{hub}/runs?name=...&limit=...` shows the recent runs of one workflow as a grid: a column per run (the current
  execution of an instance), newest first, a row per step name, and in each cell where the latest call of that step stands.
  It needs the list and read permissions and an API that reports `workflow.runs`.
- The overview of an instance lists its child workflows. Where the API reports `workflow.children` and the user may list
  and read workflows, each opens to show its own children below it, read when opened. A child appears below its parent
  as soon as it is created.
- A breadcrumb above an instance shows the workflows the user came through, from the child tree or the step details. It is
  held in memory for the tab: a direct visit, a shared link, a reload and a new tab show no ancestors, and leaving the
  instance page forgets it.
- The cleanup of entities deletes only the empty entities left ticked after a scan, and only those still empty then. It
  offers applying only where the API reports `entity.cleanupByIds`.
- `<base>/hubs/{hub}/start?name=...&version=...` fills the start form; `.../start?from={instanceId}` copies an
  instance's name, version, input and tags into it.

## With the GoldBull shell

`GoldBull.Ui.Shell` and `GoldBull.Ui.Shell.Server` supply everything this page lists:

```csharp
builder.Services.AddUiShell(o => o.StartPage = "hubs");
builder.AddUiShellServer("Authentication");
builder.Services.AddWorkflowUi(builder.Configuration);

WebApplication app = builder.Build();
app.MapUiShellServer<ShellDocument>();
```

## In a host of your own

### Services

| The host supplies | How |
|---|---|
| The Lumeo services | `AddLumeo()` |
| A signed-in user: authentication, authorization and the authentication state cascaded to the pages | `AddUiShellServer` does all of it and has no look of its own; otherwise your own authentication with `AddAuthorization()` and `AddCascadingAuthenticationState()` |
| The credential for calls to the API | an `IApiCredentialProvider`; `AddUiShellServer` registers one that sends the user's token |
| Signing in and out, if the layout offers it | an `IUiSignInActions`; `AddUiShellServer` registers one |
| The workflow module | `AddWorkflowUi(configuration)` |

`AddWorkflowUi` registers the preferences store. A store of your own, for example one that keeps a user's choices on
your server, replaces it: register it as `IUiPreferenceStore`.

### Configuration

| Key | Meaning |
|---|---|
| `WorkflowApi:BaseAddress` | Address of the workflow API as the server reaches it. Required outside the browser. |
| `WorkflowApi:Scopes`, `WorkflowApi:Resource` | What a token for the API has to carry, for an identity provider that issues one per API. |
| `WorkflowApi:RequestTimeout` | How long a screen waits for the API to answer before it shows an error with a way to try again. `00:00:30` by default; at most `00:10:00`. |
| `WorkflowApi:LongRequestTimeout` | The same for the calls that run long on the server (maintenance, deleting a hub, purges, several instances at once, the entity cleanup). `00:10:00` by default; at most `01:00:00`. |
| `WorkflowUi:DefaultTaskHub` | The task hub the entry page leads to when none was used before. Required. |
| `WorkflowUi:BasePath` | Where the screens are mounted; empty by default, the application base. See below. |

### Document, router and layout

No check can see these. A page that lacks one looks wrong or fails only when it is used.

- The document has `<base href>`, `<HeadOutlet>`, `_framework/blazor.web.js` and these:
  - `_content/Lumeo/css/lumeo.css` and `_content/Lumeo/css/lumeo-utilities.css`
  - `_content/GoldBull.Ui/ui.css`, the component kit
  - `_content/GoldBull.Workflow.Ui/workflow-ui.css`, or every `UiModule.StyleSheets` entry of the registered modules
  - `_content/Lumeo/js/theme.js`, if the user can switch the mode or colour scheme; a host with one look leaves it out
- Before any script of Lumeo runs, the document points the code editor and the charts at the copies that
  `GoldBull.Ui` serves, so that no script comes from another origin:

  ```html
  <script>
  	window.lumeoCdn = {
  		codeMirrorBase: new URL("_content/GoldBull.Ui/vendor/codemirror", document.baseURI).href,
  		echarts: new URL("_content/GoldBull.Ui/vendor/echarts/echarts.min.js", document.baseURI).href
  	};
  </script>
  ```

- Static files are served with `MapStaticAssets()`.
- With server rendering the `<body>` has `data-enhance-nav="false"`. A circuit is told the address of the page it starts
  on, so a link followed before it has taken over, if it were an enhanced navigation, would show the next page under an
  address that the circuit does not render.
- The router searches the assemblies of the modules:
  `AdditionalAssemblies="UiModuleAssemblies.GetAdditional(modules, appAssembly)"`. The endpoint mapping needs the same
  list (`AddAdditionalAssemblies`); `MapUiShellServer<TDocument>` adds it itself.
- The authentication state is cascaded to the pages, which require a signed-in user (`AuthorizeRouteView`).
- The layout renders Lumeo's `OverlayProvider` and `ToastProvider`, in the same interactive render tree as the pages.
  Without the overlay provider no dialog or confirmation opens, and without the toast provider no message shows.
- Optional parts of the component kit: `BrowserTimeZone` around the layout, `UiSignInRequiredNotice` above the page
  and `UiErrorBoundary` around it.

### Check

```csharp
app.Services.VerifyUiHost(typeof(Program).Assembly);
```

It throws when a needed service is not registered or two pages answer one route, those of the registered modules and, with
the assembly of the host passed, the host's own, and its message also lists what it cannot check.

### Look

Colours and corner radius come from Lumeo's variables (`--color-*`, `--radius-*`, `--shadow-*`), so a Lumeo colour
scheme of your own styles the screens. These custom properties are optional, each with a fallback made of those
variables:

| Property | Used for |
|---|---|
| `--ui-font-mono` | identifiers, JSON and other machine text |
| `--ui-radius-surface` | corners of surfaces and chips |
| `--ui-color-serious` | the icon of the status between warning and error |
| `--ui-chart-axis`, `--ui-chart-gridline` | axes and gridlines of the charts, lines and dots of the run graph |
| `--ui-chart-lane-0` to `--ui-chart-lane-7` | the accents that tell kinds of steps apart |

Check the contrast of your own colour scheme, in light and in dark if you offer both.

### A complete example

The `CustomHost` sample of the repository is such a host: its own document, router, layout and colour scheme, with sign-in from `GoldBull.Ui.Shell.Server` and no shell.

## Things that go wrong

- **`_framework/blazor.web.js` answers 404.** The web SDK adds the Blazor script only to a project with `.razor` files
  of its own. A host whose components all come from libraries sets
  `<RequiresAspNetWebAssets>true</RequiresAspNetWebAssets>`.
- **`MapUiShellServer` and unknown addresses.** It executes them again at `/not-found`, and failed requests at
  `/error` outside the Development environment, so a document of your own needs pages there.
- **More than one API behind sign-in.** Each needs `Scopes` or a `Resource`, or the host stops while it starts.

### With the WebAssembly render mode

- The host sets `Ui:RenderMode` to `WebAssembly`, and a document of its own renders the router and `HeadOutlet` with
  `InteractiveWebAssembly`.
- Pages that run in the browser, those of your own modules included, live in an assembly the browser project loads.
- The browser project registers the Lumeo services, `AddUiBrowserSignIn()` and `AddWorkflowUi` too, with its own
  `WorkflowUi:DefaultTaskHub` and the same `WorkflowUi:BasePath` as the host. Its API calls go through the host's forwarder, which `MapUiShellServer` maps.
- It references `Microsoft.AspNetCore.Components.WebAssembly` directly, in the version of its target framework,
  because the SDK writes the boot files only then, and sets
  `<StaticWebAssetProjectMode>Default</StaticWebAssetProjectMode>`.

## The base path

`WorkflowUi:BasePath` is empty by default, so the pages answer at the application base (`hubs/...`, `admin/...`). Any
relative path is accepted, and both the routes and the links follow it. The module reads it once, when `AddWorkflowUi`
registers it, and builds its routes then. At the empty base a page of the host that claims `hubs...` or `admin/hubs`,
`admin/keys` or `admin/maintenance` collides with the module's, and `VerifyUiHost` names both pages. `Request.PathBase`
is independent of the setting. The [guide](https://saileshbellamkonda.github.io/dotnet-projects/ui/workflow-screens.html#the-base-path) has the details,
and [Behind a reverse proxy](https://saileshbellamkonda.github.io/dotnet-projects/ui/shell.html#behind-a-reverse-proxy) covers a path prefix of a proxy.
