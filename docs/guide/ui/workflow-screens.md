# Workflow UI

> **Scope**: the Blazor screens for the workflow REST API — the `Workflow.Ui` Razor Class Library, the opt-in approval
> inbox `Workflow.Ui.Approvals` and their host `Apps.Workflow.Server`. Covers configuration, pages, control actions,
> the run graph, logs and sign-in, which are the same in both render modes (see
> [`webassembly.md`](webassembly.md) for the WebAssembly one). Building an application on the shell, theming
> and publishing the packages are in [`shell.md`](shell.md).

## Table of Contents
1. [Overview](#1-overview)
2. [Project layout](#2-project-layout)
3. [Configuration](#3-configuration)
4. [Pages and routes](#4-pages-and-routes)
5. [Workflow detail page — actions](#5-workflow-detail-page--actions)
6. [Run graph](#6-run-graph)
7. [Theming](#7-theming)
8. [What's not here yet](#8-whats-not-here-yet)
9. [Authentication](#9-authentication)
10. [Testing strategy](#10-testing-strategy)
11. [Related docs](#11-related-docs)

---

## 1. Overview

`Workflow.Ui` holds the screens for the workflow REST API (`Workflow.Api`) as a UI module that any Blazor shell can
host: a dashboard, the instances and their control actions, each run as a graph with its steps' payloads and logs,
starting a workflow, durable entities, workers, and administration. Blazor is the only frontend.

`Apps.Workflow.Server` hosts the module in the shared shell (`Ui.Shell`, `Ui.Shell.Server`), in the render mode of
`Ui:RenderMode`; `Apps.Workflow.Wasm` is its browser half for the WebAssembly one. Every page lives in `Workflow.Ui`,
not in a host: sign-in, layout and theme come from the shell, so the host is a `Program.cs` of a few registration calls.

To add the screens to an application of your own, see [Getting started](shell.md#2-getting-started-in-a-new-project),
or the package's [README](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/src/workflow/Ui/README.md) for a host without the shell.

## 2. Project layout

Contributor material, moved to [docs/dev/ui/workflow-screens.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/ui/workflow-screens.md#2-project-layout).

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
| `WorkflowApi:Scopes`, `WorkflowApi:Resource` | What a token for the API has to carry (scopes separated by spaces), for an identity provider that issues one per API; the screens' hub switcher needs `workflow.hubs.list` among them ([Authentication](#9-authentication)). |
| `WorkflowApi:RequestTimeout` | How long a call waits for the API to answer before the screen shows an error with a way to try again: `00:00:30` by default, more than zero and at most `00:10:00`; a value outside that stops the host at start. It binds `WorkflowApiClientOptions.RequestTimeout`, applies to every call to the API on the server and in the browser, and leaves the events stream of a live view alone. A timeout is not a cancellation, which a screen takes for the user having left: the screen says "the workflow API did not answer within 30 seconds. Try again." (the seconds are the limit that ran out), and "could not be reached" stays for an API that really could not be reached ([REST API](../workflow/rest-api-and-clients.md#6-the-refit-client)). |
| `WorkflowApi:LongRequestTimeout` | The same for the operations that run long on the server, such as the maintenance round, deleting a hub, purging by a filter, terminating several instances and the entity cleanup: `00:10:00` by default, more than zero and at most `01:00:00`, validated when the host starts. The rest of the calls keep `WorkflowApi:RequestTimeout`. |
| `WorkflowUi:DefaultTaskHub` | Required: 1 to 255 characters, not `.` or `..`, without `/`, `\` or control characters. Validated when the host starts. |
| `WorkflowUi:BasePath` | Where the screens are mounted: empty by default, which is the application base. Any relative path is accepted; see [the base path](#the-base-path). |

The other keys are the shell's ([`shell.md`](shell.md#4-settings)). `AddWorkflowUi` also takes a delegate that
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
per user, in the [preferences](shell.md#user-preferences) (a server-visible value, so that the page rendered ahead
already knows it); a hub whose document could not be read is not remembered. The entry page makes no call to the API.

#### The hub switcher

The header of the shell carries a **Task hub** choice (`WorkflowHubSwitcher`), which the module puts there through
`UiModule.HeaderItems` ([`shell.md`](shell.md#6-modules-navigation-and-permissions)). It lists the hubs the API gives for
the user and shows only when that is more than one. It does not show for one hub, for none, for a user who is not signed
in, where the user cannot list hubs or the API has no hub list ([below](#access-to-a-hub)), and on the **Task hubs**
administration page, which is about the hubs themselves. A host without the shell puts `<WorkflowHubSwitcher />` in its
own layout ([custom host](shell.md#8-a-custom-host)).

What choosing another hub does depends on the page:

| The user is on | Choosing another hub |
|---|---|
| A page below `hubs/{hub}` | Opens the same kind of page of the chosen hub, and drops the query, because a filter or an id of one hub means nothing in another. An instance leads to the instance list and an entity to the entity list; the instance list, the runs grid, the start form, the workers, the entity cleanup and the approval inbox lead to their own page; anything else leads to the dashboard. |
| Any other page (the administration pages, a page of a host) | Selects the hub for the tab and remembers it for the user. Nothing navigates. |

#### Access to a hub

Which hubs a user may use is the API's decision ([authorization](../workflow/rest-api-and-clients.md#3-authorization-model)).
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
- **The API answers 403** (the token does not carry `workflow.hubs.list`, see [Authentication](#9-authentication)): the user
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
preference ([user preferences](shell.md#user-preferences)), so a page rendered ahead already uses it. Without the query
feature the API's order, oldest first, applies.

### Hidden instances

An instance can be hidden: left out of lists and counts, and still reachable by its id and under its parent. A
sub-workflow is hidden unless its parent asks otherwise
([authoring guide](../workflow/authoring-guide.md)). The screens use what the API offers
([the REST fields and the capability](../workflow/rest-api-and-clients.md#hidden-instances)):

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
| Administration | `admin`; keys `admin.apiKeys`, maintenance `admin.maintenance` | `admin` |

- Bulk actions leave out the instances they do not apply to, take at most 100 per request and report what the API did
  not change. Accepted means queued, not applied.
- The activity trend is one small chart per kind on a shared scale, so no kind is told apart by colour alone, with a
  table of the same numbers. The charts are drawn by script in the browser (Apache ECharts, from the
  [packaged copy](shell.md#third-party-scripts)) into room set aside for them; totals, scale, times and the table are
  rendered without it. Each kind has the colour of its status, and hidden instances are left out.
- A form made from an input schema supports a subset of JSON Schema (`SchemaForm`); anything else is edited as JSON.
  A `pattern` is read in .NET's ECMAScript mode, which does not know all of JavaScript: one with `\p{Letter}`,
  `\p{Script=Greek}` or `\u{1F600}`, for example, makes the whole schema unsupported.
- An entity that does not exist yet can still be signalled and called. A call is read until its instance finishes.
- A cleanup apply names exactly the ticked entities, with the idle window the scan used, and deletes only those that
  still qualify. The API requires that list: it answers `400` to an apply without ids or with none, so the page offers
  an apply only while at least one entity is ticked, and an API that cannot delete only the named entities is not
  offered one.
- Deleting a hub, revoking a key and running maintenance take typing a name. A new key's raw value is shown once, masked
  until asked for, and is neither stored nor logged. A deployment without a dynamic API-key store (`501`) is explained.

### Saved filters

The list of instances keeps named filters: apply, save, rename and delete (which asks first). A saved filter is the
query of the address the list had, so only its filter values are kept.

- Kept in the user's [preferences](shell.md#user-preferences), apart per user and task hub, under a name that identifies
  the user by a hash. With the default store that is the browser's `localStorage`; a host's own store keeps them where it
  likes. Where only the name and roles of a user reach the browser (the WebAssembly render mode), the name stands for the
  user. A user nothing identifies has no saved filters.
- Nothing secret is kept, and nothing is sent to the API.
- Bounded: 25 filters, names of 64 characters, queries of 600.
- Text that cannot be understood counts as no filter. A store that fails shows a note and leaves the list working. The
  default store does not fail: where the browser blocks or has filled its storage, a change lasts for the circuit or the
  tab, without a message.
- Filters that an earlier version kept in `localStorage` are carried over to the preferences once, and the old key is
  removed.

### Command palette

A module offers commands in `UiModule.Commands` (`UiCommand`): a title, where it leads, keywords and the permissions it
takes, all of them. The workflow module offers starting a workflow, the running and the failed instances, and entity
cleanup. The shell renders the palette ([`shell.md`](shell.md#6-modules-navigation-and-permissions)); a shell of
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
`IWorkflowApprovalAuthorizer` ([REST API](../workflow/rest-api-and-clients.md#approval-routes-opt-in)). The inbox calls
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

Contributor material, moved to [docs/dev/ui/workflow-screens.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/ui/workflow-screens.md#try-it-with-the-samples).

## 5. Workflow detail page — actions

Under the title a line gives the status, the **Hidden** badge, the instance id with a copy button, the version, the
duration (or, while unfinished, when it was created) and a link to the parent. Above the title, a
[breadcrumb](#breadcrumb) leads back to the list, with the filters it had, in the same task hub.

Above the tabs stand the instance's summary, its actions and, for a failed execution, why it failed with buttons that
select the failed steps. An action shows only when the instance's status **and** the user's permissions allow it; an
unauthorized action is absent, not disabled.

| Action | Shown when | Permission (`workflow.workflows.` left out) |
|---|---|---|
| Clone with input | always; opens the start form filled from the instance | `create` |
| Restart | `Completed`, `Failed`, `Canceled` or `Terminated`, not a sub-workflow or an entity, feature `workflow.restart` | `control` and `create` |
| Terminate | `Running`, `Pending`, `Suspended` | `control` |
| Suspend | `Running`, feature `workflow.suspendResume` | `control` |
| Resume | `Suspended`, feature `workflow.suspendResume` | `control` |
| Rewind | `Failed` | `control` |
| Raise event | any status Terminate applies to; event name and optional JSON payload, validated before the call | `raiseEvent` |
| Purge | any status Terminate does not apply to, except `ContinuedAsNew` | `purge` |

- Terminate, Suspend, Resume and Rewind ask for confirmation (`ConfirmDialog`) with an optional reason; a blank one
  becomes a default such as "Terminated from the UI.". Purge is confirmed without a reason.
- Restart always starts a **new** instance.
- A successful purge replaces the page content with a success message. Every action reports success or the refusal, with
  its status code. An accepted action reloads the instance, executions and history; if that fails, what is shown stays
  and a warning says it could not be refreshed. A history that cannot be read shows an error, not an empty history.
- Rewind and Re-run from here are only queued when the API accepts them; a worker creates the new execution later, so
  the reload still reads the finished one. The page then keeps following the instance until another execution is
  current, for at most **two minutes** (see "Awaiting a new execution" in §6). Meanwhile Rewind and the step panel's re-run are disabled,
  so that no second request is sent for the same execution. An address that names the execution acted on (`?execution=`,
  as the runs grid and the approvals write it) loses that parameter once the request is accepted, so the new execution
  is shown when it exists, and a selected step is closed, since its number belongs to the old execution.

**Re-run from here** is on the step panel (§6), not among the instance's buttons: it runs a finished execution again
from the selected task (the rules are in [`engine-and-storage.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/workflow/engine-and-storage.md)).

- Shown only for the current execution of a `Completed`, `Failed` or `Terminated` instance, for a step, sub-workflow,
  entity call or approval node, when the deployment reports `workflow.rerun` and the user holds both
  `workflow.workflows.read` and `workflow.workflows.control`.
- It reads `PreviewRerunWorkflowAsync` first. The confirmation lists the tasks, events, entity locks and timers the
  preview returns, warns that side effects happen again, and takes an optional reason. The sequence number sent is
  that of the record that scheduled the task.
- Accepted is not applied. The page says the re-run was *requested*, that a new execution under Execution means it
  started, and that a worker can still refuse it, which only the worker's log says. It follows the instance for up to two
  minutes and shows the new execution when it appears, with no reload; the message then says the new execution is shown.
  If nothing appears in that time (a worker that is busy, or that refused), the message is replaced by a notice that no
  new execution has appeared yet and that Refresh reads the instance again, and the actions come back. A refusal by the
  API, of the preview or the request, is shown with the reason it gave.

**Execution picker.** When an instance has had more than one execution (one per `ContinueAsNew`, rewind or re-run),
an "Execution" picker chooses which one the run section shows; the current one is the default. The summary and the
actions always reflect the current execution. The choice is kept in `?execution=`.

### Breadcrumb

Above the title of an instance page, a navigation list named "Workflow trail" shows **Workflows**, the workflows the user
came through, and the page itself. **Workflows** leads to the list. A workflow is shown by its name, or by its instance id
while the name is not known; a crumb's tooltip is the id, and where two crumbs would read the same a screen reader hears
the id too.

The trail grows by two links only: a child workflow in the tree on the Overview tab, and the link of a sub-workflow in the
step details. Following a child that is further down the tree adds the levels between. A click with a modifier key or with
another mouse button, which opens the child elsewhere, changes nothing on this page.

- **Going back.** A crumb, the **Parent** link under the title and the browser's Back and Forward move along the trail:
  the pages left behind are kept for Forward until another child is followed. A crumb leads to the execution the address
  named when its page was last shown, and to the current execution when it named none.
- **An instance already on the trail** is never listed twice: following it as a child, from the tree or the step details,
  ends the trail there.
- **No trail.** A direct visit, a shared or copied link, a reload and a new tab show only **Workflows** and the page. The
  **Parent** link is then the way up. Reaching an instance that is not on the trail by any other link starts anew, and so
  does another task hub.
- **Leaving** the instance page for another screen forgets the trail, also when Back then returns to the page.
- **Long trails.** With more than three workflows before the page, the first one, **Show N more levels** and the last two
  show; the button shows them all and moves the focus to the first of them. A trail holds 32 pages: beyond that the
  oldest after the first are dropped, and "…" marks the gap.
- An instance whose id has a `.` or `..` segment has no page of its own address (its link leads to the list filtered by
  the id), so a click on that link records nothing.

## 6. Run graph

The run section shows one execution in tabs, with a panel for the selected step beside them:

| Tab (`?tab=`) | Shows |
|---|---|
| Graph (`graph`, the default) | a flow chart of what ran |
| Overview (`overview`) | workflow, version, execution id, scheduled start, completion, parent, tags, custom status, child workflows and, where the API does not report pending waits, pending timers |
| Timeline (`timeline`) | when each step started and how long it took |
| History (`history`) | the recorded events as a table, 100 rows at a time: the text alternative to both drawings |
| Waiting for (`pending`) | the events the current execution can take and its pending timers; where the API reports `workflow.pending` |
| Logs (`logs`) | what the execution logged ([Logs](#logs)) |

Child workflows are shown on the Overview tab as a tree; where the API reports `workflow.children` each opens to show
its own children, read when first opened, 50 at a time, with a **Show more** item for the next page and a **Try again**
item after a failed read. Following a child there extends the [breadcrumb](#breadcrumb).

**Components** (`Workflow.Ui.Components`) take data and call nothing, so another page can host them:

| Component | Takes | Shows |
|---|---|---|
| `RunGraphCanvas` | `Graph`, `Previews`, `SelectedNodeId` / `SelectedNodeIdChanged` | the graph on Lumeo's flow canvas, read-only, with pan, zoom, fit, minimap and search |
| `RunStepPanel` | `Node` with its payloads, `Loading`, `ErrorMessage`, `OnRetry`, `OnClose`, `NextExecution`, `NextExecutionHref`, `TargetInstanceHref`, `Attempts` / `OnSelectAttempt`, `OnRerun` / `RerunDisabled`, `Logs`, `OnTargetOpened` (a plain click on the link of the target instance) | input, output, details, failure and attempts of one node; the re-run button when `OnRerun` is set; the node's log lines when `Logs` is |
| `RunTimeline` | `Graph`, `SelectedNodeId` / `SelectedNodeIdChanged` | the same steps on the kit's Gantt timeline |
| `WorkflowBreadcrumb` | `ListAddress`, `Ancestors` (`TrailEntry(InstanceId, Name, ExecutionId)` items), `Truncated`, `CurrentLabel`, `HubLinks` (`WorkflowHubUrls`) | the [breadcrumb](#breadcrumb) above an instance page |

One component of the run reads for itself: `ExecutionLogView` takes `InstanceId`, `ExecutionId`, `TaskId`, `Live` and
`EarlierExecutionIds`, and shows the log. `LiveUpdatesToolbar` takes `OnRefresh`, `Refreshing` and `Following`, and shows
Refresh, the choice of how the page is kept up to date and what the live service is doing now. `ChildWorkflowNode`, the
child tree, takes the `Roots` to start from, an `AriaLabel` and the `ParentInstanceId` of the page it is on, without which
a click on a child leaves the breadcrumb alone.

### Live updates

An instance that has not finished (`Pending`, `Running` or `Suspended`) is kept up to date by the live service of the tab,
`IWorkflowLiveService` (one per Blazor Server circuit or browser application, so one **events stream per tab**: a browser
allows six connections to a host over HTTP/1.1). The detail page, its log and an entity call subscribe to an instance; a
second subscriber to the same instance shares the stream, and following another instance closes the first stream. A
screen subscribes after its first interactive render, so a page that is only rendered ahead opens nothing. The service
is registered by `AddWorkflowUi` and can be replaced by registering another before it.

| Mode | When | Chip |
|---|---|---|
| Live | the choice is Live, the API reports `workflow.events` and the user may read: the screen reads when the API announces a change | `Live` |
| Polling | the user chose an interval, or the stream is not offered (default 2 s on the server, 5 s in the browser) | `Polling 2 s` |
| Reconnecting | the stream failed: the screen is read at the default interval while the stream is opened again after 1, 2, 4, 8, 16 and then every 30 seconds; the pause starts again at 1 second once a stream answers | `Reconnecting` |
| Connecting | the first attempt to open the stream is under way (it counts as failed after 15 seconds) | `Connecting` |
| Paused | the browser tab is hidden: the stream is closed and no timer runs | `Paused` |
| Off | the user chose Off | `Off` |
| Stopped | the sign-in ended or the API refused the stream with `401` | `Sign in again` |

- **The choice** is a control of the toolbar next to **Refresh**: Live (only where the stream is offered), 1 s, 2 s, 5 s,
  10 s, 30 s and Off. It is remembered in the user's [preferences](shell.md#user-preferences) (one value for every hub:
  one word and nothing personal; a choice an earlier version kept in `localStorage` is carried over once) and applies to
  every screen. Where the stream is not offered, Live reads at the default interval,
  and that interval is what the control shows. The chip is a `status` region whose name says the mode in full, such as
  "Live updates: Polling every 2 seconds".
- **A refusal.** The stream answering `501` or `403` means it is not offered here: the screen polls and Live is no longer
  listed. `404` (the instance is gone) and `401` stop the service, and `401` shows the shell's sign-in-again bar like any
  refused call. Anything else, and a stream that ends, is a failure to wait out as in the table.
- **No gap.** The first item of every stream is a resync: the screen reads the instance and the history, and only then
  applies what follows. A resync also follows a reconnect, the return of the tab, and leaving Off. Signals that come while
  a read runs are merged into one more read, and a timer starts only after the read it asked for has ended.
- **History delta.** Where the API pages history (`workflow.historySummary`) a read starts after the last sequence number
  the page holds, and what comes back is joined to it only when its numbers follow without a gap or a repeat; otherwise the
  whole history is read again. Without the feature, and for another execution, the whole history is read. The graph, the
  step panel and the tables are built from the same history, so they change together; a read that brings nothing leaves the
  drawn graph as it is.
- **A change, a resync and a timer** differ in one thing: a timer reads the instance alone and goes on only if it moved on,
  so a short interval costs one cheap read, while a change or a resync reads everything the page may have missed.
- **Finished.** When the instance is `Completed`, `Failed`, `Canceled` or `Terminated` the page unsubscribes, the stream
  closes and no timer runs; the toolbar then has Refresh alone, which still reads. `ContinuedAsNew` is not an end: the
  instance goes on under a new execution.
- **Awaiting a new execution.** An accepted Rewind or Re-run from here is the exception: the page stays subscribed to the
  finished instance until its current execution is another one, for at most **two minutes**. The wait also ends when the
  page moves to another instance, after a purge and when the page is left. A change that arrives while the action's own
  reload is reading is kept and read once the action ends. The limits that stay: with live updates Off nothing is read by
  itself, so Refresh is needed; a tab hidden for longer than the wait needs Refresh too; and an instance that is revived
  elsewhere (another tab, the command line) is not noticed by a page that shows it as finished.
- **Logs and replies.** The stream announces no log line, so a followed log is also asked every 3 seconds while the
  stream is open. A reply that an entity call waits for is read at the default interval even when the user chose Off.
- **Tokens in a circuit.** The stream and the timer read through the same client as a click does, whose credential comes
  from the circuit's authentication state and the server's token store at each request, never from the HTTP request that
  began the circuit ([`shell.md`](shell.md#5-sign-in-and-api-calls)): a timer a day later gets a fresh token. A stream
  carries the credential it was opened with, which the API checks when the stream starts and not again, so the stream is
  not closed when that access token expires; the service closes it when the sign-in ends (`UiSessionState`, or the
  authentication state turning anonymous), and a stream that is opened again asks for a fresh credential.
- **The forwarder** (WebAssembly) drops its activity timeout for a request that accepts `text/event-stream`
  ([`webassembly.md`](webassembly.md#7-what-behaves-differently)). A connection that dies without telling anyone is
  noticed when the operating system says so; hiding and showing the tab resyncs.

**Model** (`Workflow.Ui.History`, no UI framework type): `RunGraphBuilder` reads the history of one execution into
nodes and edges, `RunGraphLayout` places them in layers from left to right, `RunGraphPreviews` collects what a hover
shows, and `RunGraphStepStates` adds what the step queue says.

- Nodes are the start, the end, and every step, sub-workflow, entity call, event, timer, entity lock and approval. A
  node is keyed by the sequence number of the history event that introduced it; the start is `-1` and the end `-2`.
- **An edge means "scheduled after"**: the later node was scheduled once the earlier one had finished. It is not a
  data dependency — history does not record one — and the graph says so.
- An execution that continued as new ends in a "continued as new" node instead of an end. The engine does not store
  the turn that continued it, so work without a recorded outcome reads "not recorded", never failed.
- An entity lock is one node from request to release. A release carries no correlating id, so the most recently
  granted lock is released first: correct for `await using (await context.LockEntitiesAsync(...))`, which C#
  disposes in last-in, first-out order, and the reason the authoring guide requires it.
- An approval is a node from its request to its decision: pending, approved, denied, timed out, or canceled when the
  workflow withdrew it. A decision names the approval's id, so one made for an approval that was asked again answers
  nothing. An approval that an ended execution left open reads canceled (not recorded when it continued as new).
  The graph reads this from history alone and needs no inbox (§4). The step panel shows the group, the description as
  text, the reason and who decided.
- Each attempt of a retried step is a node of its own. From the second attempt on, the node says which one it is, and
  the step panel lists the attempts of the call. History records the attempt number but not which node came before, so
  the link is worked out (same name and version, the number before, failed, preferring the same input); identical calls
  retried side by side cannot be told apart. Histories without the number show no attempts.
- The execution deadline decorates the start node. The builder's XML documentation lists the remaining rules.

**Queued and running.** History only says that a step was scheduled. Where the deployment reports
`workflow.stepStates`, the page reads `GetWorkflowPendingStepsAsync` and shows such a step as **queued** or
**running**, each with its own icon and label, in the graph, the timeline and the step panel. Without the feature, when
the answer is `null` (not known) or when the read fails, the step reads **scheduled**.

- Only the current execution of a `Running` instance is asked about. Each time the live service tells the page to read
  ([Live updates](#live-updates)), it reads the instance, reads the run again if the instance changed (or if the service
  said something changed), and reads the step queue if a step is still scheduled. The API records every read of the queue,
  so a short interval chosen by the user means a read of the queue for each tick while a step is scheduled.
- Nothing is read while the browser tab is hidden, and the reads stop once the run ends. An answer of `null` stops
  asking for step states.
- Without the feature the page still follows the instance, and reads the step queue not at all.

**Loading.** The history is read as a summary (`GetWorkflowHistoryPageAsync(..., summary: true)`) where the API reports
`workflow.historySummary`: each event carries a preview and a size instead of its payload. Only for the selected node
does the page read the events that introduced and settled it in full (`GetWorkflowHistoryEventAsync`), and it keeps them
while the same execution is shown. The instance's input and output are on the start and end nodes, not on the overview.
Selecting a "continued as new" node shows the next execution's id, status, start time and input (as its output), with a
link that opens that execution. Payloads are shown with the kit's `JsonViewer`: a tree, or plain text when they are not
JSON.

**Payload views.** An object or an array of objects also has a **Schema** view (property names and the types seen, read
from the document itself), and an array of objects a **Table** view. Other shapes have the tree alone. The table shows
100 rows at a time and 50 columns; the schema reads 300 properties, 8 levels and the first 200 items of an array, and
says when it stopped. Nothing in a payload is rendered as markup. The same views show custom status and entity state.

**Export.** Beside the run are two downloads of the selected execution:

- **Graph (SVG)**: built from the graph and its layout, every node with its name, kind and state, and no input, output
  or failure. It stands alone: no style sheet or custom property of the page, drawn in the viewer's current colour.
- **History (JSON)**: every event with its stored record, read again in full a page at a time (`summary=false`), through
  the route the screens read, so it holds only what the user may already read. It contains the payloads; the page says
  so. If a page cannot be read, nothing is saved.

**Address.** `?tab=`, `?step=` (a node id) and `?execution=` (a generation other than the current one) keep the view
across reloads and shared links.

**Preview.** Hovering a node, or focusing it with the keyboard, shows the start and size of its input and output. It
is shown by the style sheet, with no call to the server or the API; the canvas script places it and dismisses it on
Escape. It meets WCAG 2.2 1.4.13: the pointer can move onto it, it stays until the pointer and the focus leave, and
Escape dismisses it.

**Timeline.** A step that has not finished is an open bar while the execution runs. Once the execution has ended, a
step without a recorded finish is a mark at its start, because its length is not known.

### Keyboard use

Every node is one tab stop: Tab reaches it and Enter or Space selects it, which opens the step panel. Its name states
what it is, its state and whether it is selected, and its description what it was scheduled after. The lines between the
nodes are drawings.

| Where | Key or action | Does |
|---|---|---|
| the focused canvas | arrow keys | move the view |
| the focused canvas | `+` (or `=`), `-` | zoom in, zoom out |
| the focused canvas | `0` | fit the graph |
| a focused node out of view | focusing it | brings it into view |
| a hovered or focused node | Escape | dismisses its preview |
| the search box | Enter, again and again | selects the next node whose title contains the text; says when none does |
| the child tree | Up, Down, Right, Left | move between items, open a branch and enter it, close it |
| the breadcrumb | Tab, then Enter | reaches each crumb, follows it |
| **Show N more levels** in the breadcrumb | Enter or Space | shows the hidden crumbs and moves the focus to the first of them |
| a "Show more" or "Try again" item of the tree | Enter or Space | reads the next page, or reads again |

With a pointer: drag to pan, Ctrl or Meta plus the wheel (or the toolbar buttons) to zoom, "Fit" to fit, and click or
drag on the minimap to move the view. A plain wheel scrolls the page. The graph needs script: the nodes show after the
canvas has fitted them. A graph of more than 200 nodes draws only those in view, so Tab reaches only these until the
view moves.

### Logs

Where the deployment reports `workflow.logs` and the user holds `workflow.logs.read`, the page has a **Logs** tab with
what the selected execution's workflow and steps logged, and the step panel of a step shows that step's own lines (read
by its task id). Without either, there is no tab, no section and no read: reading the instance does not include its
logs. A UI that names its scopes (`WorkflowApi:Scopes`) has to ask for this one.

- A worker keeps lines unless its log capture is turned off
  ([Run logs](../workflow/store-and-observability.md#8-observability)).
- The level filter is a minimum, and choosing one reads from the start.
- Up to about 200 lines are read at a time, with **Load more** while there may be more. A page shorter than that is read
  on from at once, until it is made up or nothing is left. Every read asks for what comes after the last line shown.
- **Follow** (on by default) is offered while the instance runs, for a step also only while the step is unfinished. The
  live service says when to read: with the events stream it also asks every 3 seconds, because the API announces no log
  line; on a timer it asks as often as the user chose. It stops while the browser tab is hidden or the user chose Off, and
  makes one more read after the run or the step ends (not in the same look as the end, but the next one), because workers
  store lines after the fact.
- Messages and exceptions are shown as text, never as markup.
- A `501` reads as "Logs are not kept": an API in front of another store can report the feature and still keep none.
- **Logs are kept per execution.** A rewind and a re-run start a new execution, and what was logged before stays under
  the earlier one. Where the history names the earlier executions, the view offers their logs. An execution that
  continued as new is reached through the execution picker.

---

## 7. Theming

The screens carry no theme, colour or font of their own: they take their look from Lumeo's variables and the optional
`--ui-*` properties of the [theming contract](design-tokens.md#6-theming-contract-of-the-component-kit), which
`UiThemingRuleTests` enforces. The run graph and timeline take one lane colour per node kind from `--ui-chart-lane-*`;
the dashboard's trend charts take the status colours.

A host links Lumeo's style sheets, `_content/GoldBull.Ui/ui.css` and `_content/GoldBull.Workflow.Ui/workflow-ui.css`; a
shell links all of them (the last through `UiModule.StyleSheets`). `Apps.Workflow.Server` uses the shell, so its users
choose mode, colour scheme, style, base colour and radius in the [appearance menu](shell.md#the-appearance-menu);
`samples/Ui/CustomHost` shows the same screens in another look ([`shell.md`](shell.md#8-a-custom-host)).

## 8. What's not here yet

- **Push only on the detail page.** The detail page and the logs it holds follow an instance live (§6); an entity call
  waits for its reply the same way. The lists and the dashboard read when opened and on Refresh.
- **No definition preview.** The graph is of a run; workflows are code, so there is no graph before one.
- **Task hubs** cannot be added from the UI: administration initializes and deletes the hubs the API is configured with.
- **Restart** creates a new instance; there is no restart in place.
- **The approval inbox** is not part of the shipped apps; a host adds it (§4).
- **One node per user.** Sign-in tokens live in the memory of the server
  ([`shell.md`](shell.md#5-sign-in-and-api-calls)).

## 9. Authentication

The screens hold no sign-in of their own. A host supplies a signed-in user and an `IApiCredentialProvider` for the calls
to the API. `Ui.Shell.Server` does both; `Apps.Workflow.Server` configures it under `Authentication`, where `Mode` is
required (`Oidc`, or `Development` for one fixed user). The modes, the sign-in endpoints, the session lifetime and the
forwarder of the WebAssembly render mode are described in [`shell.md`](shell.md#5-sign-in-and-api-calls).

**Scopes.** An identity provider that issues scopes has to grant the ones for what a user is to do, as the API's
policy names (`workflow.discovery.read`, `workflow.workflows.list`, `workflow.workflows.read`, ...; see
[What needs a feature and a permission](#what-needs-a-feature-and-a-permission)); the admin screens need
`workflow.admin`. Name them in `Authentication:Oidc:Scope`, or in `WorkflowApi:Scopes` for a token meant for the API
alone.

**Listing task hubs.** The hub switcher and the access pages need `workflow.hubs.list` in the user's token: add it to
`WorkflowApi:Scopes` (or `Authentication:Oidc:Scope`) with the others. The API serves the list only to a JWT bearer token,
so an API key does not do, and a token without the scope is refused, which the screens treat as a user who cannot list hubs
([Access to a hub](#access-to-a-hub)). A token without a `workflow_hub` claim lists every hub; a claim restricts the list to the hubs it names.

What the API checks does not depend on the screens; see
[`workflow/rest-api-and-clients.md`](../workflow/rest-api-and-clients.md#3-authorization-model).

## 10. Testing strategy

Contributor material, moved to [docs/dev/ui/workflow-screens.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/ui/workflow-screens.md#10-testing-strategy).

## 11. Related docs

- [`shell.md`](shell.md) — building an application on the shell, theming, fonts and publishing.
- [`webassembly.md`](webassembly.md) — the WebAssembly render mode (`Apps.Workflow.Wasm`).
- [`design-tokens.md`](design-tokens.md) — the theming contract the screens follow and the default colour scheme of the
  shared shell.
- [`workflow/rest-api-and-clients.md`](../workflow/rest-api-and-clients.md) — the API the screens call.
- [`architecture.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/architecture.md) — the product/tier model and dependency rules this project layout follows.
