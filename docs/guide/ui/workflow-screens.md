# Workflow UI

> **Scope**: the Blazor screens for the workflow REST API: the `Workflow.Ui` Razor Class Library, the opt-in approval
> inbox `Workflow.Ui.Approvals` and their host `Apps.Workflow.Server`. Covers configuration, pages, control actions,
> the run graph, logs and sign-in, which are the same in both render modes (see
> [the WebAssembly render mode guide](webassembly.md) for the WebAssembly one). Building an application on the shell, theming
> and publishing the packages are in [the UI shell guide](shell.md).

## Table of Contents
1. [Overview](#1-overview)
2. [Project layout](#2-project-layout)
3. [Configuration](#3-configuration)
4. [Pages and routes](#4-pages-and-routes)
5. [Workflow detail page: actions](workflow-screens-detail-page-and-run-graph.md#5-workflow-detail-page--actions)
6. [Run graph](workflow-screens-detail-page-and-run-graph.md#6-run-graph)
7. [Theming](workflow-screens-detail-page-and-run-graph.md#7-theming)
8. [What's not here yet](workflow-screens-detail-page-and-run-graph.md#8-whats-not-here-yet)
9. [Authentication](workflow-screens-detail-page-and-run-graph.md#9-authentication)
10. [Testing strategy](workflow-screens-detail-page-and-run-graph.md#10-testing-strategy)
11. [Related docs](workflow-screens-detail-page-and-run-graph.md#11-related-docs)

---

## 1. Overview

`Workflow.Ui` holds the screens for the workflow REST API (`Workflow.Api`) as a UI module that any Blazor shell can
host: a dashboard, the instances and their control actions, each run as a graph with its steps' payloads and logs,
starting a workflow, durable entities, workers, and administration. Blazor is the only frontend.

`Apps.Workflow.Server` hosts the module in the shared shell (`Ui.Shell`, `Ui.Shell.Server`), in the render mode of
`Ui:RenderMode`; `Apps.Workflow.Wasm` is its browser half for the WebAssembly one. Every page lives in `Workflow.Ui`,
not in a host: sign-in, layout and theme come from the shell, so the host is a `Program.cs` of a few registration calls.

To add the screens to an application of your own, see [Getting started](shell.md#2-getting-started-in-a-new-project),
or the package's README (`src/workflow/Ui/README.md`) for a host without the shell.

## 2. Project layout

Contributor material, moved to `docs/dev/ui/workflow-screens.md`.

## 3. Configuration

```jsonc
// appsettings.json of the host
{
  "Ui": { "RenderMode": "Server" },              // Server (default) or WebAssembly
  "Authentication": {                             // sign-in — §9
    "Mode": "Oidc",
    "Oidc": { "Authority": "", "ClientId": "", "ClientSecret": "", "Scope": "openid profile" }
  },
  "WorkflowApi": {
    "BaseAddress": "https://localhost:5443",     // the REST API, as the server reaches it
    "RequestTimeout": "00:00:30",                // optional: how long a screen waits for the API to answer
    "LongRequestTimeout": "00:10:00"             // optional: the same for the calls that run long on the server
  },
  "WorkflowUi": {
    "DefaultTaskHub": "default",                 // the task hub the entry page leads to when none was used before
    "BasePath": ""                               // optional: where the screens are mounted; empty is the application base
  }
}
```

| Key | Meaning |
|---|---|
| `WorkflowApi:BaseAddress` | Required outside the browser; `AddWorkflowUi` throws without it. |
| `WorkflowApi:Scopes`, `WorkflowApi:Resource` | What a token for the API has to carry (scopes separated by spaces), for an identity provider that issues one per API; the screens' hub switcher needs `workflow.hubs.list` among them ([Authentication](workflow-screens-detail-page-and-run-graph.md#9-authentication)). |
| `WorkflowApi:RequestTimeout` | How long a call waits for the API to answer before the screen shows an error with a way to try again: `00:00:30` by default, more than zero and at most `00:10:00`; a value outside that stops the host at start. It binds `WorkflowApiClientOptions.RequestTimeout`, applies to every call to the API on the server and in the browser, and leaves the events stream of a live view alone. A timeout is not a cancellation, which a screen takes for the user having left: the screen says "the workflow API did not answer within 30 seconds. Try again." (the seconds are the limit that ran out), and "could not be reached" stays for an API that really could not be reached ([REST API](../workflow/rest-api-and-clients-hosting-and-the-refit-client.md#6-the-refit-client)). |
| `WorkflowApi:LongRequestTimeout` | The same for the operations that run long on the server, such as the maintenance round, deleting a hub, purging by a filter, terminating several instances and the entity cleanup: `00:10:00` by default, more than zero and at most `01:00:00`, validated when the host starts. The rest of the calls keep `WorkflowApi:RequestTimeout`. |
| `WorkflowUi:DefaultTaskHub` | Required: 1 to 255 characters, not `.` or `..`, without `/`, `\` or control characters. Validated when the host starts. |
| `WorkflowUi:BasePath` | Where the screens are mounted: empty by default, which is the application base. Any relative path is accepted; see [the base path](#the-base-path). |

The other keys are the shell's ([shell settings](shell.md#4-settings)). `AddWorkflowUi` also takes a delegate that
sets `WorkflowUiOptions` after the configuration is bound.

**Task hubs.** The REST API is multi-tenant by route (`{taskHub}`), and so are the screens: the hub is in the address,
`<base>/hubs/{hub}/...`, so a reload, a shared link and a bookmark keep it, and every tab has its own. A page below
`hubs/{hub}` takes its hub from the address and selects it (`WorkflowHubSelection`). The administration pages have no hub
in their address: they use the hub selected in the tab, else the one the user last used, else
`WorkflowUi:DefaultTaskHub`, and where the hubs are listed only one the user may use (else the first listed). Switching
the hub there checks the new one again before anything of it is shown. The user changes hub with
[the hub switcher in the header](#the-hub-switcher).

**The hub in the address.** A hub name is encoded as one path segment. A name that cannot be a hub (empty, longer than
255 characters, `.` or `..`, or holding `/`, `\` or a control character) shows "Task hub not available" in place of the
page, and nothing is asked of the API for it. The addresses without a hub are not served: they answer the shell's
not-found page. An instance id and an entity key are encoded one segment at a time, so a `/` in them stays a separator,
as the routes take both as the rest of the address. An instance id with a `.` or `..` segment has no address of its own,
because a browser resolves such a segment as a path: its link goes to the instance list filtered by that id.

**The entry page.** `<base>` and `<base>/hubs` lead to `<base>/hubs/{hub}`, replacing the entry in the history: the hub
the user last used, else `WorkflowUi:DefaultTaskHub`. At the empty base only `hubs` is the entry, because the empty
address belongs to the shell's start page. A hub is remembered once a page of it has read the API's discovery document,
per user, in the [preferences](shell-sign-in-modules-and-theming.md#user-preferences) (a server-visible value, so that the page rendered ahead
already knows it); a hub whose document could not be read is not remembered. The entry page makes no call to the API.

#### The hub switcher

The header of the shell carries a **Task hub** choice (`WorkflowHubSwitcher`), which the module puts there through
`UiModule.HeaderItems` ([modules, navigation and permissions](shell-sign-in-modules-and-theming.md#6-modules-navigation-and-permissions)). It lists the hubs the API gives for
the user and shows only when that is more than one. It does not show for one hub, for none, for a user who is not signed
in, where the user cannot list hubs or the API has no hub list ([below](#access-to-a-hub)), and on the **Task hubs**
administration page, which is about the hubs themselves. A host without the shell puts `<WorkflowHubSwitcher />` in its
own layout ([custom host](shell-sign-in-modules-and-theming.md#8-a-custom-host)).

What choosing another hub does depends on the page:

| The user is on | Choosing another hub |
|---|---|
| A page below `hubs/{hub}` | Opens the same kind of page of the chosen hub, and drops the query, because a filter or an id of one hub means nothing in another. An instance leads to the instance list, an entity to the entity list and a schedule to the schedule list; the instance list, the runs grid, the start form, the schedule list, the workers, the entity cleanup and the approval inbox lead to their own page; anything else leads to the dashboard. |
| Any other page (the administration pages, a page of a host) | Selects the hub for the tab and remembers it for the user. Nothing navigates. |

#### Access to a hub

Which hubs a user may use is the API's decision ([authorization](../workflow/rest-api-and-clients-planes-and-authorization.md#3-authorization-model)).
The screens read the list of hubs once per tab, and again after a sign-in change, so a hub added later shows after a
reload. A read that failed, or took longer than ten seconds, is not kept. Before a page shows anything it checks the hub list, the hub in the address, the hub's discovery document and the
rights the page needs, and in place of the page it shows one of three pages. Each keeps the address, so nothing redirects,
and offers "Sign in with another account" where the host has a sign-in.

| Page | Shown when | What it says |
|---|---|---|
| **No access to task hubs** | The user is signed in, but the API lists no hub for them, or a hub that is listed refuses the discovery document, which means the token lacks the scopes. | "You are signed in as ..., but no task hub is available to you. Ask an administrator for access." The entry page says the same. |
| **Task hub not available** | The hub in the address is not a usable name, does not exist, or is not one of the user's. | "Task hub '...' does not exist, or you do not have access to it." It is one message for a hub that does not exist and one that is forbidden, so that a name cannot be probed. Where the hub list is known, a link leads to each hub the user may use. The refused hub is never asked anything, and the menu and palette follow the user's own hub, not the refused one. |
| **Access denied** | The hub is the user's, but the page needs a right the user does not hold. | "You do not have permission to open this page." A link leads to the dashboard of the hub, or to the start page for a page that has no hub. |

Where the hub list is not known the screens fall back to the hub's own discovery document, and the user sees:

- **The API answers 404 for the list** (an API without the hub-list route), or cannot be reached, or does not accept the
  sign-in: the list is unavailable. There is no switcher. The answer is not kept, so the next page and the switcher on the
  next navigation ask again, and the switcher appears once the API answers. A hub in the address that the API refuses shows
  "Task hub not available", without links to other hubs.
- **The API answers 403** (the token does not carry `workflow.hubs.list`, see [Authentication](workflow-screens-detail-page-and-run-graph.md#9-authentication)): the user
  cannot list hubs. There is no switcher and the user works in one hub, the one in the address, else the selected one, else
  the one used last, else `WorkflowUi:DefaultTaskHub`. The refusal is kept until the sign-in changes, and a hub the API
  refuses shows "Task hub not available", without links.

In both cases a refused hub of the address does not stay selected: the tab keeps the hub it had, and the menu and palette
lead to that one.

#### Menu and palette links

The navigation menu and the command palette of the shell lead to the hub of the page the user is on, and on a page without
a hub in its address to the hub selected in the tab. After a hub is refused they lead to the user's own hub. The menu
renders each as an ordinary link, so a new tab opens the right hub, and the palette works the address out when a command
is chosen.

#### The base path

`WorkflowUi:BasePath` is where the screens are mounted, and the routes of the pages and the links of the screens both
follow it, whatever it is. The module reads it once, when `AddWorkflowUi` registers it, and builds its routes then, when
the application starts: set it in the configuration or in the delegate, not later. A browser project reads its own
`wwwroot/appsettings.json`, not the host's configuration, so it needs the same value there
([WebAssembly](webassembly.md#3-configuration)). A value with a scheme, a query or a fragment stops the host at start.

At the empty base the routes are literal: a page of a host that claims `hubs...` or `admin/hubs`, `admin/keys` or
`admin/maintenance` collides with one of the module, and `VerifyUiHost` names both pages when the host starts
([the check](shell.md#2-getting-started-in-a-new-project)). `Request.PathBase`, the prefix that `UsePathBase` or a
reverse proxy gives the whole application, is independent of this value. For a proxy, and for the start page of a host
whose screens are moved, see [Behind a reverse proxy](shell.md#behind-a-reverse-proxy).

## 4. Pages and routes

Routes are relative to the application base and start with the base path, `<base>` below. Each page requires a
signed-in user and wraps one view component in `WorkflowHubScope`. The apps and the demo mount the screens at the
application base and set the shell's `StartPage` to `hubs`, the entry page there, so that their root address leads to the
dashboard of a hub; the apps compute it from `WorkflowUi:BasePath`, so it follows screens that are moved. The shell sample and its browser project, which hold other modules, and the custom host sample mount
them at `workflow`; the shell sample sets `StartPage` to `workflow`, the entry page there, and the root page of the
custom host links to it.

| Route | Page | Purpose |
|---|---|---|
| `<base>`, `<base>/hubs` | `WorkflowEntryPage` | Leads to the dashboard of the hub the user last used, else the configured one (above). |
| `<base>/hubs/{hub}` | `WorkflowDashboardPage` | Instances per status, each linking to the list; healthy and stale workers; activity of the last 24 hours by hour; instances that failed in that time. |
| `<base>/hubs/{hub}/instances` | `WorkflowListPage` | Instances, 50 at a time, with filters, total count, selection and bulk actions, and saved filters. Query: `name`, `id`, `status`, `tag`, `createdFrom`, `createdTo`, `completedFrom`, `completedTo`, `sort` ([order](#order-of-the-list)), `showHidden` ([hidden instances](#hidden-instances)). |
| `<base>/hubs/{hub}/instances/{*InstanceId}` | `WorkflowDetailPage` | One instance: summary, actions (§5), overview, run graph, step panel, timeline, history, pending waits and logs (§6). Query: `tab`, `step`, `execution`. |
| `<base>/hubs/{hub}/start` | `StartWorkflowPage` | Starts an instance: a definition picked from the API's list or typed name and version, a form made from the input schema or JSON, optional instance id, tags, start time (local time), a reuse-if-status choice and, where the API knows them, **Start hidden**. Query: `name` and `version` fill the form; `from={instanceId}` copies an instance's name, version, input, tags and whether it is hidden. |
| `<base>/hubs/{hub}/runs` | `RunsGridPage` | The recent runs of one workflow name as a grid: runs are columns, newest first (25 unless asked, at most 100), step names are rows, and a run opens its detail page. Query: `name`, `limit`. |
| `<base>/hubs/{hub}/entities` | `EntityListPage` | Durable entities. Query: `prefix` (of the instance id), `locked`. |
| `<base>/hubs/{hub}/entities/{EntityName}/{*EntityKey}` | `EntityDetailPage` | State; for a locked entity, its pending operations and a confirmed force release; signalling and calling it. |
| `<base>/hubs/{hub}/entities/cleanup` | `EntityCleanupPage` | Scan, then apply: reports entities holding a lock and empty idle entities; a confirmed apply deletes the empty ones left ticked, and only those. |
| `<base>/hubs/{hub}/schedules` | `ScheduleListPage` | The [schedules](../workflow/schedules.md) of the hub, 50 at a time, with workflow, timing, state, next run and last error; **New schedule** opens the form. |
| `<base>/hubs/{hub}/schedules/{*ScheduleId}` | `ScheduleDetailPage` | One schedule: its fields, last error, the next and recent runs and the input; pause or resume, edit, trigger now, backfill, and delete after a confirmation. |
| `<base>/hubs/{hub}/connectors` | `ConnectorListPage` | The [connector](#connectors) versions published to the hub, by name, newest version first. |
| `<base>/hubs/{hub}/connectors/publish` | `ConnectorPublishPage` | Checks and publishes a connector document. |
| `<base>/hubs/{hub}/connectors/import` | `ConnectorImportPage` | Drafts a connector document from an OpenAPI file. |
| `<base>/hubs/{hub}/connectors/{Name}/versions/{Version}` | `ConnectorVersionPage` | One version: its steps and document; retire, block and test. |
| `<base>/hubs/{hub}/workers` | `WorkerListPage` | The workers of the hub, each healthy or stale, with its heartbeat and definitions. |
| `<base>/admin/hubs` | `AdminHubsPage` | Initializes and deletes the task hubs the API serves. |
| `<base>/admin/keys` | `AdminKeysPage` | Creates, lists and revokes the hub's API keys. |
| `<base>/admin/maintenance` | `AdminMaintenancePage` | Runs one round of store maintenance. |

The approval inbox adds two routes of its own ([below](#approval-inbox-opt-in)).

Every screen has loading, empty, error-with-retry, signed-out, forbidden and feature-off states, shows the HTTP status
code of a refused call rather than an exception, and cancels its calls when it leaves the page. A call that gets no
response is worded as "the workflow API could not be reached". Ids in links are escaped one path segment at a time
(`WorkflowUiUrls`).

### Time filters of the list

**Created from** and **Completed from** include the time entered. **Created before** and **Completed before**
(`createdTo` and `completedTo` in the address) do not: an instance created or completed exactly then is not listed. The
fields take whole minutes, so to include a minute, enter the next one.

### Order of the list

Where the API offers the query feature, the list comes newest first. An address with no `sort` means the order the user
picked last, or newest first when none was picked, so a link or a saved filter without `sort` follows the user's choice;
`sort=createdAsc` or `sort=createdDesc` fixes it. Only a pick on the screen (the order field with **Search**, or the
**Created** heading) is remembered, not what a link or a saved filter orders. The remembered order is a server-visible
preference ([user preferences](shell-sign-in-modules-and-theming.md#user-preferences)), so a page rendered ahead already uses it. Without the query
feature the API's order, oldest first, applies.

### Hidden instances

An instance can be hidden: left out of lists and counts, and still reachable by its id and under its parent. A
sub-workflow is hidden unless its parent asks otherwise
([authoring guide](../workflow/authoring-guide.md)). The screens use what the API offers
([the REST fields and the capability](../workflow/rest-api-and-clients-planes-and-authorization.md#hidden-instances)):

- **The list** has a **Show hidden** check, which applies at once together with what is typed in the other fields (with
  a time that cannot be read, the error shows and the next **Search** applies the check). A hidden row carries a
  **Hidden** badge. While hidden instances are left out, an empty list says that they, most sub-workflows among them, are
  not listed.
- **The dashboard** counts, charts and lists without hidden instances, and so does the runs grid; neither has a switch.
  Their empty texts say so.
- **The start form** has **Start hidden**. A copy of a hidden instance starts with it checked and says why; the user can
  clear it. A restart keeps the flag.
- **The detail page** shows the **Hidden** badge beside the status, and the child tree marks the hidden children it
  reads from the API. The children at the top of the tree come from the history of the execution, which does not say
  whether a child is hidden, so they carry no badge.

Against an API without the capability the check and the start option are not shown; a `showHidden=true` in an address is
kept there and not sent.

### What needs a feature and a permission

The screens ask the API's discovery document, which takes `workflow.discovery.read`, and leave out what it does not
grant. A control is hidden, not disabled. This hides markup only: the API checks every call.

| What | Feature | Permission (`workflow.` prefix left out) |
|---|---|---|
| Dashboard and Instances entries | `workflow.query` | `workflows.list` |
| Order of the instances, completion time filters | `workflow.query` | `workflows.list` |
| **Show hidden** on the list, **Start hidden** on the start form | `workflow.hidden` | `workflows.list` on the list, `workflows.create` on the form |
| Terminate, suspend, resume selected instances | `workflow.bulkControl`; suspend and resume also `workflow.suspendResume` | `workflows.control` |
| Purge selected instances | `workflow.purge` | `workflows.purge` |
| Activity trend on the dashboard | `workflow.trend`, `workflow.query` | `workflows.list` |
| Runs entry and grid | `workflow.runs` | `workflows.list`, `workflows.read` |
| Child workflows opening to their own children | `workflow.children` | `workflows.list`, `workflows.read` |
| Definition picker and schema form | `definition.list` | `workflows.create` |
| Restart | `workflow.restart` | `workflows.control` and `workflows.create` |
| Re-run from here | `workflow.rerun` | `workflows.read` and `workflows.control` |
| Pending waits tab | `workflow.pending` | `workflows.read` |
| History read a page at a time | `workflow.historySummary` | `workflows.read` |
| Queued and running steps | `workflow.stepStates` | `workflows.read` |
| Logs | `workflow.logs` | `logs.read` |
| Live in the choice of updates (the events stream) | `workflow.events` | `workflows.read` |
| Entities entry | `entity.query` | `entities.read` |
| Number of entities | `entity.count`, `entity.query` | `entities.read` |
| Apply a cleanup | `entity.cleanupByIds` | `entities.clean` |
| Signal an entity | `entity.signal` | `entities.signal` |
| Call an entity | `entity.call` | `entities.signal` and `workflows.create` |
| Workers page and dashboard tiles | `worker.list` | `workers.read` |
| Schedules entry and pages | `workflow.schedules` | `schedules.read` |
| Create, edit, pause, resume, trigger, backfill and delete a schedule | `workflow.schedules` | `schedules.manage` |
| Connectors entry and pages | `connectors` | `connectors.read` |
| Publish and import a connector, retire and block a version | `connectors` | `connectors.publish` |
| Test a connector operation | `connectors` | `connectors.publish` and `workflows.create` |
| Administration | `admin`; keys `admin.apiKeys`, maintenance `admin.maintenance` | `admin` |

- Bulk actions leave out the instances they do not apply to, take at most 100 per request and report what the API did
  not change. Accepted means queued, not applied.
- The activity trend is one small chart per kind on a shared scale, so no kind is told apart by colour alone, with a
  table of the same numbers. The charts are drawn by script in the browser (Apache ECharts, from the
  [packaged copy](shell-sign-in-modules-and-theming.md#third-party-scripts)) into room set aside for them; totals, scale, times and the table are
  rendered without it. Each kind has the colour of its status, and hidden instances are left out.
- A form made from an input schema supports a subset of JSON Schema (`SchemaForm`); anything else is edited as JSON.
  A `pattern` is read in .NET's ECMAScript mode, which does not know all of JavaScript: one with `\p{Letter}`,
  `\p{Script=Greek}` or `\u{1F600}`, for example, makes the whole schema unsupported.
- The schedule form takes a cron expression with a time zone or an interval written `[d.]hh:mm:ss`, and local times for
  the start and the end. The screens start nothing by themselves: the host of the API has to run a
  [scheduler](../workflow/schedules.md#1-what-has-to-be-in-place).
- An entity that does not exist yet can still be signalled and called. A call is read until its instance finishes.
- A cleanup apply names exactly the ticked entities, with the idle window the scan used, and deletes only those that
  still qualify. The API requires that list: it answers `400` to an apply without ids or with none, so the page offers
  an apply only while at least one entity is ticked, and an API that cannot delete only the named entities is not
  offered one.
- Deleting a hub, revoking a key and running maintenance take typing a name. A new key's raw value is shown once, masked
  until asked for, and is neither stored nor logged. A deployment without a dynamic API-key store (`501`) is explained.
- `AdminKeysPage` has a "Workflow names" field: one pattern per line (`*` matches any run of characters, `?` one
  character, everything else is literal), and an empty field makes an unrestricted key. Only the line breaks are trimmed,
  an empty line is ignored, and a line of white space only is refused in the form. The list shows each key's patterns, or
  "all names" for a key without a limit (a key from an older API reads as that too). A key limited by names cannot have
  the `workflow.store` or `workflow.admin` scope: the API answers `400` with the reason, which the page shows. When the
  API answers a limited request with a key that has no limit (an API that predates the field ignores it), the page does
  not report success: it warns that the key was created without the limit and asks you to revoke it from the list.

### Connectors

The screens of the [connectors published to a task hub](../workflow/rest-connectors.md#7-publish-connectors) show for a
hub whose API serves the connector routes and whose store keeps connectors. While the API has publishing off, no user
holds `connectors.publish`, so only the list and the version page remain. The publish and import pages check the feature
only: a user who opens their address without the permission gets the form, and the API refuses the call.

- **The list** shows connector, version, status, who published it and when. **Import from OpenAPI** and **Publish a
  document** show to a user who may publish.
- **The version page** shows the status, the SHA-256, who published and last changed it, the operations, the step names a
  connection has to hold in `AllowedSteps`, and the document. Everything read from the document is shown as text.
  **Retire** shows for an active version and asks for confirmation. **Block** shows until the version is blocked and
  asks you to type the connector name.
- **Test an operation**, on the version page of a version that is not blocked: pick the operation, name a connection and
  fill the arguments in a form made from the input schema. **It sends a real request.** The page then opens the instance
  that runs the test.
- **Publish a connector** takes a JSON file of at most 1 MiB, or text that you paste or edit. A document over 16 KiB is
  shown read-only with **Download**, except under the WebAssembly render mode. **Check** lists the problems, or the
  version and the step names, and stores nothing. **Publish** opens the new version.
- **Import from OpenAPI** takes a name, a version, optional operation patterns and a JSON or YAML file of at most 10 MiB,
  never an address. **Draft connector** shows the errors, the warnings, the authentication the connection needs and the
  draft. **Continue to publishing** carries the draft to the publish page, and **Download draft** saves it.

### Saved filters

The list of instances keeps named filters: apply, save, rename and delete (which asks first). A saved filter is the
query of the address the list had, so only its filter values are kept.

- Kept in the user's [preferences](shell-sign-in-modules-and-theming.md#user-preferences), apart per user and task hub, under a name that identifies
  the user by a hash. With the default store that is the browser's `localStorage`; a host's own store keeps them where it
  likes. Where only the name and roles of a user reach the browser (the WebAssembly render mode), the name stands for the
  user. A user nothing identifies has no saved filters.
- Nothing secret is kept, and nothing is sent to the API.
- Bounded: 25 filters, names of 64 characters, queries of 600.
- Text that cannot be understood counts as no filter. A store that fails shows a note and leaves the list working.
- Where the browser blocks its storage, the list says that saved filters are not available in this browser. Where the
  storage is full, a saved change lasts for the circuit or the tab, and a message says that the browser did not keep it.
  A store of your own is asked the same way when it implements `IUiPreferencePersistence`.
- Filters that an earlier version kept in `localStorage` are carried over to the preferences once. The old key is removed
  only after the store has kept them.

### Command palette

A module offers commands in `UiModule.Commands` (`UiCommand`): a title, where it leads, keywords and the permissions it
takes, all of them. The workflow module offers starting a workflow, the running and the failed instances, and entity
cleanup. The shell renders the palette ([modules, navigation and permissions](shell-sign-in-modules-and-theming.md#6-modules-navigation-and-permissions)); a shell of
its own may ignore the commands.

### Approval inbox (opt-in)

The inbox is a project of its own, `Workflow.Ui.Approvals`. A host routes every page of an assembly it loads, so only
a separate assembly leaves a host that did not ask for the inbox without a route or a link. `Workflow.Ui` does not
reference it. `Apps.Workflow.Server` and `Apps.Workflow.Wasm` do not add it.

Add the `GoldBull.Workflow.Ui.Approvals` package to the host, and to the browser project when pages run there, then:

```csharp
builder.Services.AddWorkflowUi(builder.Configuration);
builder.Services.AddWorkflowApprovalsUi();   // after AddWorkflowUi; in the browser project too, when pages run there
```

The API has to offer approvals as well: it maps `MapWorkflowApprovalApi()` and registers an
`IWorkflowApprovalAuthorizer` ([REST API](../workflow/rest-api-and-clients-planes-and-authorization.md#approval-routes-opt-in)). The inbox calls
that API with `IWorkflowApprovalApiClient`, under the same downstream API name, scopes and forwarder as the screens.

| Route | Component | Purpose |
|---|---|---|
| `<base>/hubs/{hub}/approvals` | `ApprovalInboxView` | Approvals of the caller's approval groups, pending ones by default, with "Load more". Query: `status` (a published status name, or `All`), `group`, `instance`. |
| `<base>/hubs/{hub}/approvals/{ApprovalId}` | `ApprovalDetailView` | One approval in full: group, description, instance and run, requested and expiry times, and the outcome. |

- **Visibility.** The navigation entry needs the `approvals` feature and `workflow.approvals.read`
  (`WorkflowApprovalsUiPermissions.INBOX`). Without either the screens say so and read nothing. Approve and deny are
  offered only with `workflow.approvals.decide`, which needs a signed-in user.
- **Deciding.** Both decisions are confirmed in a dialog that shows the whole description. A denial needs a reason and
  none is sent without one. The reason is kept in the instance's history, which everyone who may read the instance
  can see.
- **Text, never markup.** A description is whatever the workflow wrote, and is shown as text.
- **Too late.** A decision the API refuses is explained (already decided or withdrawn, expired, not visible, not
  allowed), and the screen reads anew. When the API did not answer, the screen says that the decision may or may not
  have been recorded.
- **Asked again.** A rewind or a re-run asks again under a new approval id. The one it replaces is closed or already
  decided, never pending, and its screen links the instance's pending approvals.
- **Expiry.** The engine ends an approval at its expiry, so one offers no decision once it expired. A pending approval
  with an hour or less left carries an "Expires in N min" warning. The **Expires** column sorts the rows that are loaded
  (the API's order until it is chosen), and a note says so while more can be loaded. An open inbox looks at the clock
  every 30 seconds, so the warnings and the decision buttons follow.

#### Try it with the samples

Contributor material, moved to `docs/dev/ui/workflow-screens.md`.

## 5. Workflow detail page — actions

Moved to [Workflow UI: the detail page, the run graph, theming and testing](workflow-screens-detail-page-and-run-graph.md#5-workflow-detail-page--actions).

### Breadcrumb

Moved to [Workflow UI: the detail page, the run graph, theming and testing](workflow-screens-detail-page-and-run-graph.md#breadcrumb).

## 6. Run graph

Moved to [Workflow UI: the detail page, the run graph, theming and testing](workflow-screens-detail-page-and-run-graph.md#6-run-graph).

### Live updates

Moved to [Workflow UI: the detail page, the run graph, theming and testing](workflow-screens-detail-page-and-run-graph.md#live-updates).

### Keyboard use

Moved to [Workflow UI: the detail page, the run graph, theming and testing](workflow-screens-detail-page-and-run-graph.md#keyboard-use).

### Logs

Moved to [Workflow UI: the detail page, the run graph, theming and testing](workflow-screens-detail-page-and-run-graph.md#logs).

## 7. Theming

Moved to [Workflow UI: the detail page, the run graph, theming and testing](workflow-screens-detail-page-and-run-graph.md#7-theming).

## 8. What's not here yet

Moved to [Workflow UI: the detail page, the run graph, theming and testing](workflow-screens-detail-page-and-run-graph.md#8-whats-not-here-yet).

## 9. Authentication

Moved to [Workflow UI: the detail page, the run graph, theming and testing](workflow-screens-detail-page-and-run-graph.md#9-authentication).

## 10. Testing strategy

Moved to [Workflow UI: the detail page, the run graph, theming and testing](workflow-screens-detail-page-and-run-graph.md#10-testing-strategy).

## 11. Related docs

Moved to [Workflow UI: the detail page, the run graph, theming and testing](workflow-screens-detail-page-and-run-graph.md#11-related-docs).
