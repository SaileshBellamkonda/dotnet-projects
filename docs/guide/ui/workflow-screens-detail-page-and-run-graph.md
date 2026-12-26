# Workflow UI: the detail page, the run graph, theming and testing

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
from the selected task (the rules are in `docs/dev/workflow/engine-and-storage.md`).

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
| History (`history`) | the recorded events as a table, 100 rows at a time, shown as cards on a screen narrower than 600 px: the text alternative to both drawings |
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
  10 s, 30 s and Off. It is remembered in the user's [preferences](shell-sign-in-modules-and-theming.md#user-preferences) (one value for every hub:
  one word and nothing personal; a choice an earlier version kept in `localStorage` is carried over once, and its old key stays until the store has kept it) and applies to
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
  began the circuit ([sign-in and API calls](shell-sign-in-modules-and-theming.md#5-sign-in-and-api-calls)): a timer a day later gets a fresh token. A stream
  carries the credential it was opened with, which the API checks when the stream starts and not again, so the stream is
  not closed when that access token expires; the service closes it when the sign-in ends (`UiSessionState`, or the
  authentication state turning anonymous), and a stream that is opened again asks for a fresh credential.
- **The forwarder** (WebAssembly) drops its activity timeout for a request that accepts `text/event-stream`
  ([what behaves differently in WebAssembly](webassembly.md#7-what-behaves-differently)). A connection that dies without telling anyone is
  noticed when the operating system says so; hiding and showing the tab resyncs.

**Model** (`Workflow.Ui.History`, no UI framework type): `RunGraphBuilder` reads the history of one execution into
nodes and edges, `RunGraphLayout` places them in layers from left to right, `RunGraphPreviews` collects what a hover
shows, and `RunGraphStepStates` adds what the step queue says.

- Nodes are the start, the end, and every step, sub-workflow, entity call, event, timer, entity lock and approval. A
  node is keyed by the sequence number of the history event that introduced it; the start is `-1` and the end `-2`.
- **An edge means "scheduled after"**: the later node was scheduled once the earlier one had finished. It is not a
  data dependency (history does not record one), and the graph says so.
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
choose mode, colour scheme, style, base colour and radius in the [appearance menu](shell-sign-in-modules-and-theming.md#the-appearance-menu);
`samples/Ui/CustomHost` shows the same screens in another look ([a custom host](shell-sign-in-modules-and-theming.md#8-a-custom-host)).

## 8. What's not here yet

- ⚠️ **Push only on the detail page.** The detail page and the logs it holds follow an instance live (§6); an entity call
  waits for its reply the same way. The lists and the dashboard read when opened and on Refresh.
- **No definition preview.** The graph is of a run; workflows are code, so there is no graph before one.
- ⚠️ **Task hubs** cannot be added from the UI: administration initializes and deletes the hubs the API is configured with.
- **Restart** creates a new instance; there is no restart in place.
- **The approval inbox** is not part of the shipped apps; a host adds it (§4).
- ⚠️ **One node per user.** Sign-in tokens live in the memory of the server
  ([sign-in and API calls](shell-sign-in-modules-and-theming.md#5-sign-in-and-api-calls)).

## 9. Authentication

The screens hold no sign-in of their own. A host supplies a signed-in user and an `IApiCredentialProvider` for the calls
to the API. `Ui.Shell.Server` does both; `Apps.Workflow.Server` configures it under `Authentication`, where `Mode` is
required (`Oidc`, or `Development` for one fixed user). The modes, the sign-in endpoints, the session lifetime and the
forwarder of the WebAssembly render mode are described in [sign-in and API calls](shell-sign-in-modules-and-theming.md#5-sign-in-and-api-calls).

**Scopes.** An identity provider that issues scopes has to grant the ones for what a user is to do, as the API's
policy names (`workflow.discovery.read`, `workflow.workflows.list`, `workflow.workflows.read`, ...; see
[What needs a feature and a permission](workflow-screens.md#what-needs-a-feature-and-a-permission)); the admin screens need
`workflow.admin`. Name them in `Authentication:Oidc:Scope`, or in `WorkflowApi:Scopes` for a token meant for the API
alone.

**Listing task hubs.** The hub switcher and the access pages need `workflow.hubs.list` in the user's token: add it to
`WorkflowApi:Scopes` (or `Authentication:Oidc:Scope`) with the others. The API serves the list only to a JWT bearer token,
so an API key does not do, and a token without the scope is refused, which the screens treat as a user who cannot list hubs
([Access to a hub](workflow-screens.md#access-to-a-hub)). A token without a `workflow_hub` claim lists every hub; a claim restricts the list to the hubs it names.

What the API checks does not depend on the screens; see
[the authorization model](../workflow/rest-api-and-clients-planes-and-authorization.md#3-authorization-model).

## 10. Testing strategy

Contributor material, moved to `docs/dev/ui/workflow-screens.md`.

## 11. Related docs

- [UI shell](shell.md): building an application on the shell, theming, fonts and publishing.
- [WebAssembly render mode](webassembly.md): the WebAssembly render mode (`Apps.Workflow.Wasm`).
- [Design tokens](design-tokens.md): the theming contract the screens follow and the default colour scheme of the
  shared shell.
- [Workflow REST API and Clients](../workflow/rest-api-and-clients.md): the API the screens call.
- `docs/dev/architecture.md`: the product/tier model and dependency rules this project layout follows.
