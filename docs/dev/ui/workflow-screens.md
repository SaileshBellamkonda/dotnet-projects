# Workflow screens — contributor notes

## 2. Project layout

```
src/apps/Workflow/Server/     Apps.Workflow.Server.csproj      the host: shell, sign-in and the workflow module
src/apps/Workflow/Wasm/       Apps.Workflow.Wasm.csproj        its browser half, for the WebAssembly render mode
src/workflow/Ui/              Workflow.Ui.csproj               Razor Class Library — every Workflow page/component
src/workflow/Ui/Approvals/    Workflow.Ui.Approvals.csproj     the opt-in approval inbox — §4
src/foundation/Ui/            Ui.csproj                        the component kit; below it the contracts and the shell
src/workflow/Api/Client/      Workflow.Api.Client.csproj       hand-written Refit client the screens call
```

`Workflow.Ui` references exactly `Ui`, `Ui.Abstractions` and `Workflow.Api.Client`, and never reaches a shell, so any
shell can host it. The host references the shell and the module; that is a composition root's own privileged reference
(`Apps.*` is exempt from the cross-product rule). No workflow-specific type appears in `Ui`. The rules are in
[Blazor UI layering](../architecture.md#blazor-ui-layering).

```
src/workflow/Ui/
├── Pages/                   The pages — one file per page, routed by the generated assembly (below), listed in §4
├── Components/              the views the pages wrap, RunGraphCanvas (and its script), RunStepPanel, RunTimeline, ChildWorkflowNode, LiveUpdatesToolbar — §6; WorkflowBreadcrumb — "The workflow trail" below
├── History/                 RunGraphBuilder / RunGraphLayout / RunGraphPreviews — pure model of one run, §6
├── Live/                    IWorkflowLiveService and the choice, state and subscription types around it — §6 "Live updates"
├── Services/                filters, addresses, WorkflowPageRoutes, API calls, the permission provider and WorkflowTrail
├── Options/                 WorkflowUiOptions
├── wwwroot/workflow-ui.css  styles of the components above; a shell links it (§7)
├── Approvals/               the separate project Workflow.Ui.Approvals, excluded from Workflow.Ui's own items
├── README.md                what a host of its own has to supply, shipped with the package
└── Workflow*.cs             module registration, permissions, URLs and the selected task hub
```

The host's whole composition is `AddUiShell`, `AddUiShellServer("Authentication")`, `AddWorkflowUi(configuration)`,
`VerifyUiHost`, `UseHttpsRedirection` and `MapUiShellServer<ShellDocument>`
(`src/apps/Workflow/Server/Program.cs`).

#### The schedule screens

`ScheduleListPage` (`hubs/{Hub}/schedules`) and `ScheduleDetailPage` (`hubs/{Hub}/schedules/{*ScheduleId}`) wrap
`ScheduleListView` and `ScheduleDetailView`. They call `IWorkflowScheduleApiClient`, which is apart from the main client
because a host maps the schedule routes apart. The entry and the pages need the permission `ui.schedules`; the actions
need the manage policy. `ScheduleEditDialog` creates and edits, and `ScheduleForm` holds what it shows and builds the
definition. A trigger keeps its request id until the API gives a definite answer, so that a repeat after no answer
starts nothing twice.

#### Routes are built when the application starts

The pages carry no `@page` directive. A route is a `[Route]` attribute, which takes a constant, and the router and the
endpoint table cannot be configured at run time, so a module whose addresses follow `WorkflowUi:BasePath` describes its
pages and builds the routable classes when it is registered:

- `WorkflowPageRoutes.For(basePath)` (`Services/`) lists one `UiPageRoute` per page with its templates below the base: the
  entry page at `/<base>` and `/<base>/hubs` (at the empty base only `/hubs`), the pages of a hub below `hubs/{Hub}` and the
  administration pages below `admin/`. `ApprovalPageRoutes.For(basePath)` (`Approvals/Services/`) does the same for the two
  approval pages. `CreateModule` and `AddWorkflowApprovalsUi` pass the list to `UiRouteAssemblies.Build` and hand the
  assembly it returns to the `UiModule`; the router reads it through `UiModuleAssemblies.GetAdditional`.
- **To add a page:** write it without `@page`, with `[Parameter] public string? Hub { get; set; }` when it is bound to a hub
  and `<WorkflowHubScope Hub="@Hub">` around its view (a page without a hub in its address wraps `<WorkflowHubScope>`), and
  add its `UiPageRoute` to the list of its module. A page that is not in the list has no address.
- **What `UiRouteAssemblies` emits** (`src/foundation/Ui`): for each page a public sealed class `<PageName>Route` that derives
  from the page, repeats one `[Route]` per template (the attribute is not inherited) and calls the page's parameterless
  constructor. `[Authorize]` and the page's other attributes are not copied: the framework reads them with inheritance. The
  assembly is built with `PersistedAssemblyBuilder`, saved to memory and loaded from the bytes. Its name is the prefix and 16
  hexadecimal characters of a hash of the pages and their templates, and it is cached by that name: the same description gives
  one assembly per process, and a different base gives another. A page that is abstract, sealed, generic, not public, not a
  component or without a public parameterless constructor, a template that does not start with `/` and a page named twice are
  refused.
- **Why `Ui` keeps its AOT claim:** `Build` is marked `[RequiresDynamicCode]` and `[RequiresUnreferencedCode]`, so the warning
  lands on its callers, `Workflow.Ui` and `Workflow.Ui.Approvals` (`IsAotCompatible` is `false` in both), and `Ui` itself builds nothing. The cost is a runtime
  that can emit code; the WebAssembly browser is one.
- **The start-up check:** `VerifyUiHost` takes the exported components with a `[Route]` from the registered modules' assemblies
  and, when the host passes its own, from that one, normalizes the templates (`UiRouteTemplates`: case, parameter names,
  constraints and the slashes at both ends do not count; `{*path}` stays different from `{path}`) and throws, naming both
  pages and the route, when two types answer one. A second page with one template would make the router fail to build its
  whole table and the server answer 500.
- **Proofs in a browser:** `WasmGeneratedRouteTests` (`test/apps/Workflow/Wasm/Selenium/`) runs the Debug WebAssembly client,
  which calls `AddWorkflowUi` itself, so the browser emits and loads the assembly: a click on a menu link, a deep link with a
  slash in the id, and a reload that keeps the hub. `WasmTrimmedPublishTests` runs the client as the Release publish carries it,
  after the trimmer. It is opt-in: the variable `WORKFLOW_TRIMMED_SERVER_PUBLISH` names the folder of the published Server host
  (absolute, or relative to the repository root), and without it the test is skipped. CI sets it: the `build-linux` job
  publishes the hosts and `browser-wasm` runs the test ([CI pipeline](../ci.md#ci-pipeline)). To run it locally, make
  the input with `-f net10.0`, which a publish of these projects needs because they multi-target:

  ```bash
  dotnet publish src/apps/Workflow/Wasm/Apps.Workflow.Wasm.csproj -c Release -f net10.0 -o artifacts/workflow-trim/wasm
  dotnet publish src/apps/Workflow/Server/Apps.Workflow.Server.csproj -c Release -f net10.0 -o artifacts/workflow-trim/server
  export WORKFLOW_TRIMMED_SERVER_PUBLISH=artifacts/workflow-trim/server
  ```

#### Try it with the samples

The shell sample (`samples/Ui/ShellApp`) shows the inbox over the sample workflow API (`samples/Web/WorkflowApi`).
The sample worker (`samples/Web/WorkflowWorker`) has a `PurchaseApprovalWorkflow` that asks the group
`demo-approvers`. The API checks every token, so a decision is recorded under the subject of whoever signed in. The
"approvals demo" launch profiles are for a developer's own machine only: with `Approvals:DemoGroup` the API puts every
signed-in caller into the group, a setting it refuses outside Development (name a claim of your tokens in
`Approvals:GroupClaimType` to take the groups from the identity provider instead). All commands run from the repository
root and need a Docker engine for PostgreSQL.

**An identity provider of your own** is needed, with:

- an **API** audience, and the scopes `workflow.discovery.read`, `workflow.workflows.list`, `workflow.workflows.read`,
  `workflow.logs.read`, `workflow.workflows.create`, `workflow.approvals.read`, `workflow.approvals.decide` and
  `workflow.admin`. The API reads them from the `scope` or `scp` claim of the access token;
- a **web client** for the shell: authorization code with PKCE and refresh tokens, redirect URI
  `https://localhost:52890/signin-oidc`, post-logout redirect URI `https://localhost:52890/signout-callback-oidc`,
  allowed every scope above but `workflow.admin`;
- a **service client** for the worker's startup: client credentials, allowed `workflow.admin`.

The repository's own provider for tests (`test/foundation/Ui/TestIdentityProvider`) runs only inside a test process. The
browser test of this demo (`ShellApprovalTests`) obtains the worker's token from it, with the authorization code flow
(`connect/authorize` with `scope=workflow.admin`, then `connect/token`).

**Secrets stay outside the repository.** The API key of the worker, the admin token and the client secrets are given as
environment variables, never in `launchSettings.json` or an `appsettings` file.

1. Trust the development certificate once: `dotnet dev-certs https --trust` (on Linux, follow what it prints).
2. Start PostgreSQL and create the schema:

   ```bash
   docker run --rm -d --name workflow-demo -p 5432:5432 -e POSTGRES_PASSWORD=demo postgres:16-alpine
   until docker exec workflow-demo pg_isready -h 127.0.0.1 -U postgres; do sleep 1; done
   docker exec -i workflow-demo psql -U postgres -v ON_ERROR_STOP=1 < database/postgresql/core/00001-baseline.pgsql
   docker exec -i workflow-demo psql -U postgres -v ON_ERROR_STOP=1 < database/postgresql/workflow/00001-baseline.pgsql
   ```

3. Make up the API key the worker will use (`openssl rand -hex 32`), and give it to both. Start the API, then the
   worker, which creates the task hub through it, then the shell, each in a terminal of its own:

   ```bash
   export WorkflowApi__TaskHubs__default__ConnectionString="Host=localhost;Database=postgres;Username=postgres;Password=demo"
   export WorkflowApi__Authentication__Authority="https://your-identity-provider"
   export WorkflowApi__Authentication__Audience="your-api-audience"
   export WorkflowApi__Authentication__ApiKeys__0__Key="the-key-you-made-up"
   export WorkflowApi__Authentication__ApiKeys__0__Scopes="workflow.store"
   dotnet run --project samples/Web/WorkflowApi --launch-profile "Web.WorkflowApi (approvals demo)"
   ```

   The worker needs the admin token only while it starts, to create its task hub; the store key does not allow that.
   Obtain one from the token endpoint of your provider with the service client:

   ```bash
   export WorkflowWorker__ApiKey="the-key-you-made-up"
   export WorkflowWorker__AdminToken="$(curl --silent --fail https://your-identity-provider/your-token-endpoint \
     --data grant_type=client_credentials --data scope=workflow.admin \
     --data-urlencode client_id="$ADMIN_CLIENT_ID" --data-urlencode client_secret="$ADMIN_CLIENT_SECRET" | jq -r .access_token)"
   dotnet run --project samples/Web/WorkflowWorker --launch-profile "Web.WorkflowWorker (approvals demo)"
   ```

   Some providers also want an `audience` or `resource` parameter in that request. A worker whose token the API refuses
   stops at startup with a store error: unauthorized, or forbidden when the scope is missing. A token expires, so ask for
   a new one before the next start.

   ```bash
   export Authentication__Oidc__Authority="https://your-identity-provider"
   export Authentication__Oidc__ClientId="your-web-client"
   export Authentication__Oidc__ClientSecret="your-web-client-secret"
   dotnet run --project samples/Ui/ShellApp --launch-profile "Ui.ShellApp (approvals demo)"
   ```

4. Request: open `https://localhost:52890/workflow/hubs/default/start`, sign in, enter the name `PurchaseApprovalWorkflow`, the
   version `V1` and the input `{"description":"Buy 3 laptops"}`, and start it.
5. Decide: open `https://localhost:52890/workflow/hubs/default/approvals` and approve or deny. The instance then completes, its
   output holds the decision and the reason, and the step panel of the approval's node says who decided.
6. Stop the three processes and `docker stop workflow-demo`, which removes the database.

#### The hub gate

`WorkflowHubScope` wraps every page and builds nothing of the screen until it has answered, so that a hub that is not the
user's sends no request. Its order is fixed, and a step that refuses stops the rest:

1. **The hub list** (`WorkflowHubAccess`, `GET /v1/api/hubs`). An empty list shows "No access to task hubs". The list and a
   403 (`NotListable`) are kept until the authentication state changes; a 404, another failure, a rejected sign-in and not
   being signed in (`Unavailable`, `SignedOut`) are not kept and are asked again. Questions asked while a read runs share it.
   A read is given up after ten seconds as a failure, and a listed name that no address can hold is left out. The switcher,
   which the layout keeps, asks again on a navigation while it has no list, and after a sign-in change.
2. **The hub of the address**, when the page has one. A name that is not valid, or a hub missing from a known list, shows
   "Task hub not available" and asks nothing of that hub. With a known list the user's own hub is selected (the one the tab
   holds if listed, else the one used last, else the configured one, else the first) and the refused hub is marked
   (`WorkflowHubSelection.MarkRefused`), so that `WorkflowNavLinkResolver` ignores the address of a refused hub and leads
   the menu and the palette to the selected one. Without a list a name that is not valid selects and marks nothing.
3. **The discovery document** of the selected hub. A refusal shows "Task hub not available" where the list is unknown and
   "No access to task hubs" where the hub is listed, which means the token lacks the scopes. Without a list the gate then
   puts the selection back as it was (`WorkflowHubSelection.Restore`) and marks the hub of the address as refused.
4. **The rights of the page**, from `Requires`, asked of the same document. A missing one shows "Access denied". A
   discovery that cannot be read is no answer about access: the screen is built and reports it itself, with its retry.

The words are in `WorkflowAccessWords`: the same message for an unknown and a forbidden hub is deliberate, since the API
answers a restricted caller 403 for both. The switcher never selects a hub on a page with a hub in its address; it
navigates, and the scope selects from the new address, so the address and the selection cannot differ. A page that has no
hub in its address is not gated by an address step and selects the held, remembered or configured hub, with a known list
only a listed one (else the first listed). A switch of the hub there runs the gate again; a selection the gate makes itself
does not. The hub list needs
`workflow.hubs.list` and a JWT; the API key policy refuses it. Which screens show for which answers is proved in the
browser suites of both render modes (`test/apps/Workflow/Server/Selenium`, `test/apps/Workflow/Wasm/Selenium`).

#### The run graph, the tree and hidden instances

- `RunGraphCanvas` is Lumeo's `FlowCanvas`, read-only; `RunGraphFlow` turns positions and sizes of the run model into its
  nodes and edges. Its script adds what the canvas lacks (view keys, Ctrl or Meta wheel, reveal of a focused node,
  node descriptions, preview dismissal). The nodes show only after the first fit.
- `ChildWorkflowNode` hosts one Lumeo `TreeView`; a read writes only into the list of the item it was started for.
- The screens never ask for hidden instances except the list, with its check, and offer neither the check nor the start
  option unless the API reports `workflow.hidden`. The top of the child tree comes from history, which carries no flag.

#### The workflow trail

The [breadcrumb](../../guide/ui/workflow-screens-detail-page-and-run-graph.md#breadcrumb) is fed by `WorkflowTrail` (`Services/`) and drawn by
`WorkflowBreadcrumb`, which shows what it is given and calls no API.

- **Memory only, one per tab.** The service is scoped: one for each circuit, one for each application in WebAssembly.
  Nothing goes into the address, a cookie or the browser's storage, so a shared link cannot claim a path its reader never
  walked. The prerender has a scope of its own, so a page loaded directly shows the same at first paint and once
  interactive: no ancestors.
- **Entries and cursor.** A `TrailEntry` is an instance id, the workflow name once read and the execution the address
  named. A cursor marks the page shown; the entries after it are what Forward restores. At most 32 entries
  (`MAXIMUM_ENTRIES`): the first stays and the oldest after it go, which `Truncated` reports.
- **A link is held by its target.** A click and the navigation it makes are two events with no promised order, so
  `Opened` keeps the link (the page it is on, the levels between, the child) and `Arrived` applies it only when the page
  arrived at is that child and the page before it is the one the link is on. Another navigation in between, by a crumb, the
  menu or Back, therefore never hangs a child under the wrong parent. A click seen after its arrival repairs that arrival
  from the trail as it was before.
- **Plain clicks only.** `WorkflowTrail.IsPlainLeftClick` (main button, no modifier) guards both links; another click
  opens the page elsewhere and records nothing. A link that leads to the filtered list (an id with a dot segment) records
  nothing either.
- **Leaving.** The instance page calls `Leave` when it is disposed. Only the page the cursor is on forgets the trail, and a
  held link still leads on, since the disposal can come before the arrival.
- **Who tells the trail.** `InstanceDetailView` calls `Arrived` each time its address changes (a crumb has to name the
  execution shown last), `SetName` after a read and `Leave` on disposal. The two links are reported through the public
  parameters `ChildWorkflowNode.ParentInstanceId` and `RunStepPanel.OnTargetOpened`. Crumb addresses come from
  `WorkflowHubUrls.Instance(instanceId, executionId)`, which names no execution for an instance that has no page of its own.
- **Click order, as measured.** In the browser suites of both render modes (`BreadcrumbTests`, `WasmBreadcrumbTests`, in
  Chrome) the click reached the app before the navigation: a circuit receives the click before the change of the location,
  and in WebAssembly the click handler has returned before the app is told of the new address. The trail does not rely on
  it, and the tests in `test/workflow/Ui/` cover both orders.

## 10. Testing strategy

| Layer | Where | Proves |
|---|---|---|
| bUnit component tests and pure model tests | `test/workflow/Ui/`, `test/workflow/Ui/Approvals/` | screens, components, registration, permissions, routes, and the run model, layout and previews. They drive a fake API client and run no script: panning, zooming, the minimap and dismissing a preview need a browser. The live service is tested on its own with a clock the test moves and a hand-written events stream (`Live/`); the screens are tested with a service that says by hand when to read. |
| Kit and shell tests | `test/foundation/Ui/` | components, clients, sign-in and forwarder against an in-process identity provider |
| Rules | `test/architecture` (`UiLayeringRuleTests`, `UiThemingRuleTests`, `UiLibraryRuleTests`) | the layering and theming contracts, and that the earlier component library stays out |
| Host tests | `test/apps/Workflow/Server/` | the host is wired: routes, options, shell and sign-in |
| Browser suites (Selenium) | `test/apps/Workflow/Server/Selenium/` (click-through in Chrome, Firefox and Edge, the rest in Chrome), `test/apps/Workflow/Wasm/Selenium/` (Chrome) | click-through round trips, axe-core accessibility of every screen at phone and desktop width in light and dark, keyboard-only use (navigation, the run graph, confirmed and bulk actions), the breadcrumb (walking the child tree, Back and Forward, reload and new tab, a long trail on a phone), logs, live updates (a pushed change shown with no refresh, polling when the stream is cut, the choice of an interval and its being remembered, a hidden tab), the step preview on hover and focus and its dismissal (WCAG 1.4.13), the minimap following pan and zoom, the run exports saved as files (history JSON, graph SVG), the absence of the approval inbox in a host that did not opt in, and sign-in through a test identity provider |
| Sample browser suites | `test/samples/Ui/ShellApp/`, `test/samples/Ui/CustomHost/` | the shell and a custom host around the screens, ShellApp with the signed-in user and role shown and the fonts with the font service blocked or reachable; the approval demo test carries `Category=Docker` |
| Real-store round trips | `test/workflow/Api/Integration/` | API level, no rendered page: a real worker and PostgreSQL prove the actions the buttons send change an instance |

None of them substitutes for the others. How CI runs them is in
[the CI pipeline](../ci.md#ci-pipeline).
