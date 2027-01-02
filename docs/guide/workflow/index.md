# Workflow documentation

> **Scope**: index into the documentation for GoldBull's first-party Workflow subsystem: a from-scratch
> durable-execution engine (deliberately under 10% API-shape overlap with `Microsoft.DurableTask.Core`,
> independently named), its three storage providers (PostgreSQL, an HTTP passthrough onto a remote deployment and an
> in-memory one for demos and tests),
> its REST API and client, its pre-built step libraries, and its Blazor screens (Server and WebAssembly render
> modes). Each doc below covers one concern; read the one matching what you're trying to do rather
> than this index cover to cover.

## Which doc do I want?

| I want to... | Read |
|---|---|
| Try the engine, the REST API and the screens on one machine | [Workflow demo](demo.md) |
| Write a workflow, a step, or a durable entity | [Workflow authoring guide](authoring-guide.md) |
| Understand how the engine dispatches/replays work, or how the PostgreSQL provider persists it | `docs/dev/workflow/engine-and-storage.md` |
| Implement or consume the store contract, or watch the engine's telemetry | [Workflow store and observability](store-and-observability.md) |
| Call the REST API, host it, or consume it from .NET code | [Workflow REST API and clients](rest-api-and-clients.md) |
| Start a workflow on a cron expression or at an interval | [Workflow schedules](schedules.md) |
| Test workflows: skip time, fake steps, replay a history | [Testing workflows](testing.md) |
| Use a pre-built step (HTTP, mail, generic data, ServiceNow, NetTiller) instead of writing one | [Workflow step libraries](step-libraries.md) |
| Give steps named connections to external services, with secrets and limits | [Workflow connections](connections.md) |
| Call a REST service from a JSON document, or publish one to a task hub without a restart | [REST connectors defined as data](rest-connectors.md) |
| Send messages to a broker, or start and signal workflows from a queue or topic | [Workflow messaging](messaging.md) |
| Work with objects in S3 or Azure Blob storage | [Workflow object storage](object-storage.md) |
| Work on the UI, including the run graph, logs and the approval inbox | [Workflow UI guide](../ui/workflow-screens.md) · [WebAssembly render mode](../ui/webassembly.md) (WebAssembly render mode) |
| Host the screens in an application of your own: shell, sign-in, theming, packages | [UI shell guide](../ui/shell.md) |
| Understand the dependency rules these projects follow | `docs/dev/architecture.md` |
| Follow naming/formatting/testing conventions when editing Workflow code | `docs/dev/code-standards.md` |

## The project family, at a glance

| Tier | Project | What it is |
|---|---|---|
| Contract | `Workflow.Abstractions` | The storage SPI and the wire/persistence model, plus the shared infrastructure meter. Zero `PackageReference`. |
| Library | `Workflow` | The engine itself: authoring base types, dispatch/replay, the work-item pump, `WorkflowClient`. No storage or transport of its own. |
| Library | `Workflow.Api` | The REST API, packaged as a library with no entry point; a host composes it with a storage provider. |
| Library | `Workflow.Store.PostgreSQL` | The primary storage provider, against the scripts in `database/postgresql/workflow/`. |
| Library | `Workflow.Store.Http` | The second storage provider: an `IWorkflowStore` that forwards onto a remote deployment's store plane over HTTP, for a worker that can't reach PostgreSQL directly. |
| Library | `Workflow.Store.InMemory` | A storage provider that keeps everything in [process memory](store-and-observability.md#9-the-in-memory-store): for demos and tests, not for production. |
| Library | `Workflow.Store.ConformanceKit` | The shared test-only suite that runs the same behavioural contract against every storage provider. |
| Library | `Workflow.Testing` | A [test environment and a replayer](testing.md) for the workflows of an application. |
| Library | `Workflow.Api.Client` | The hand-written Refit client for the REST API. Declares no `ProjectReference` at all. |
| Library | `Workflow.Steps.Data`, `Workflow.Steps.Http`, `Workflow.Steps.Mail`, `Workflow.Steps.Ssh` | Pre-built step libraries a workflow can plug in instead of writing its own integration. |
| Library | `Workflow.Steps.Slack` | [Slack message steps and approval cards](collaboration-slack.md). |
| Library | `Workflow.Steps.Teams` | [Teams message steps and approval cards](collaboration-teams.md). |
| Library | `Workflow.Steps.GitHub`, `Workflow.Steps.GitLab` | [GitHub and GitLab steps](collaboration-source-control.md). |
| Library | `Workflow.Steps.AzureDevOps` | [Azure DevOps steps](collaboration-azure-devops.md). |
| Library | `Workflow.Steps.Jira` | [Jira and Jira Service Management steps](collaboration-jira.md). |
| Library | `Workflow.Steps.RabbitMq`, `Workflow.Steps.ServiceBus`, `Workflow.Steps.Kafka`, `Workflow.Steps.Sqs` | [Send steps and consumers for RabbitMQ, Azure Service Bus, Kafka and Amazon SQS](messaging.md). |
| Library | `Workflow.Triggers` | The part the [message consumers](messaging.md) share: it turns a message into a workflow start or an event, once per message key. |
| Library | `Workflow.Steps.S3`, `Workflow.Steps.AzureBlob` | [S3 and Azure Blob steps](object-storage.md). |
| Contract / Library | `ServiceNow.Workflow.Abstractions`, `ServiceNow.Workflow` (in `servicenow/`) | The ServiceNow step library and the ITSM ticket-dedup workflow ([ITSM ticket dedup guide](../itsm-ticket-dedup/index.md)), one of the sanctioned cross-product exceptions that references `Workflow` for `[Step]`/`StepResponse<T>`/worker-builder types. |
| Contract / Library | `NetTiller.Workflow.Abstractions`, `NetTiller.Workflow`, `NetTiller.Workflow.Steps` (in `nettiller/`) | The NetTiller workflow layer (steps and workflows over the standalone `NetTiller` network-device automation library), the other sanctioned cross-product exception. See [NetTiller overview](../nettiller/index.md). |
| Library | `Workflow.Ui` | The Blazor screens as a UI module for any shell: pages, components, the run graph. |
| Library | `Workflow.Ui.Approvals` | The Blazor approval inbox, added only by a host that asks for it ([approval inbox](../ui/workflow-screens.md#approval-inbox-opt-in)). |
| Foundation | `Ui`, `Ui.Abstractions` (`src/foundation/Ui/`) | The reusable component kit the Workflow UI projects build on, and the contracts that modules and shells share. |
| Foundation | `Ui.Shell`, `Ui.Shell.Server` (`src/foundation/Ui/Shell/`) | The default shell: layout and theme and, on the server, sign-in and the forwarding of the browser's API calls. |
| App | `Apps.Workflow.Server`, `Apps.Workflow.Wasm` | The runnable host and its browser half. |

The package id of a library is `GoldBull.` followed by its project name. To write a store of your own, reference
`GoldBull.Workflow.Abstractions` and check it with the xUnit v3 suites of `GoldBull.Workflow.Store.ConformanceKit`
([store and observability](store-and-observability.md#5-the-iworkflowstore-spi)).

Dependency rules follow this repo's general product/tier model (`docs/dev/architecture.md`): `Workflow.Api` and
`Workflow.Store.PostgreSQL` never reference each other directly. A host (`samples/Web/WorkflowApi`) is the
composition root that wires them together. The UI host (`Apps.Workflow.Server`) wires the shell, sign-in and the
screens, and reaches the API over HTTP.

## Two independently-run processes, not one

The REST API (a control/observation plane) and the dispatching worker (`AddWorkflowWorker`, which actually claims
and executes work) are separate composition roots, typically two processes pointed at the same store and task
hub, not one `Program.cs` doing both. See [`authoring-guide.md` §6](authoring-guide-retries-entities-and-registration.md#6-registration) for what
registers which; `samples/Web/WorkflowWorker/Program.cs` is the runnable example of a worker host, and
`samples/Web/WorkflowApi/Program.cs` the matching REST API host.

## Durable entities in one sentence

An entity is not a separate concept from a workflow; it is an ordinary workflow instance addressed as
`@{name}@{key}`, single-writer by construction because only one claim on that instance can be outstanding at a
time. `engine-and-storage.md` §4 covers why no dedicated entities table exists in the schema; `authoring-guide.md`
§5 covers writing and calling one.
