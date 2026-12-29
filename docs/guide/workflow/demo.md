# Workflow demo

`samples/Web/WorkflowDemo`
runs the workflow product end to end on your machine, with a small online shop as the scenario. One process holds two web
apps: one serves the [REST API](rest-api-and-clients.md) of three task hubs and runs their workers, the other serves the
[workflow screens](../ui/workflow-screens.md) and calls the first. The data is in PostgreSQL, or in the memory of the
process if you [start it without a database](#start-it-without-a-database). Every step is a fake that calls nothing
outside the process.

> [!WARNING]
> It is for Development only. Nobody signs in, authorization is off and both apps listen on this machine only. Do not
> take its security settings into a host of your own.

## Prerequisites

- A clone of the repository and the .NET 10 SDK: the demo is a sample, not a package.
- For PostgreSQL, the default, either a container engine (Docker or a compatible one) or a PostgreSQL 16 or later
  database of your own. The [in-memory store](#start-it-without-a-database) needs neither.

## Start it with a container

From the repository root:

```bash
dotnet run --project samples/Web/WorkflowDemo
```

Open the screens at `http://localhost:5281`; the API is at `http://localhost:5280`. The screens are at the root of their
address and open at the Orders hub, `http://localhost:5281/hubs/orders`; the other hubs are at
`http://localhost:5281/hubs/support` and `http://localhost:5281/hubs/platform`. The hub switcher in the header moves
between the three. The demo starts a
`postgres:16-alpine` container, applies the `core` and `workflow` scripts to it and removes it when you stop the demo.
**No data survives a stop.**

## Start it on your own database

Apply the `core` scripts, then the `workflow` scripts, as [database setup](../database-setup.md) says, and give the demo
the connection string:

```bash
export Demo__PostgreSql__ConnectionString='Host=localhost;Database=workflow_demo;Username=...;Password=...'
dotnet run --project samples/Web/WorkflowDemo
```

The demo then starts no container and runs no script against the database. What it stores stays there. The role needs the
[routine privileges](../database-setup.md#routine-privileges) of an application role. The demo's one connection also runs
the store maintenance, and removing expired partitions takes a
[member of `goldbull_owner`](../database-setup.md#workflow-partition-maintenance-role) (or a superuser): with another
role the maintenance logs refusals.

## Start it without a database

```bash
dotnet run --project samples/Web/WorkflowDemo -- --Demo:Store=InMemory
```

The demo then starts no container, opens no database connection and gives each hub the
[in-memory store](store-and-observability.md#9-the-in-memory-store). The screens, the API and the seeded instances are
the same as with PostgreSQL. All data is in the memory of the one process, so **nothing survives a stop**, which the
demo also logs at startup. A connection string set together with `InMemory` is refused: remove one of the two. The
store is not meant for production.

## Settings

| Setting | Default | What it does |
|---|---|---|
| `Demo:Store` | `PostgreSql` | Where the data is kept: `PostgreSql` or `InMemory`, in any case. Blank means `PostgreSql`. |
| `Demo:PostgreSql:ConnectionString` | empty | The database to use; empty starts a container. Must be empty with `InMemory`. |
| `Demo:Seed` | `true` | Starts a few instances at startup, each only when no instance has its id yet. |
| `Demo:Api:Url` | `http://localhost:5280` | Where the API listens. A plain `http` address of this machine only: the host is `localhost` or a loopback IP address. |
| `Demo:Ui:Url` | `http://localhost:5281` | Where the screens listen, with the same restriction. |
| `Observability:OtlpEndpoint` | none | Where to send telemetry over OTLP. |

The API also answers `/health`. The demo stops with a message that says why when the environment is not Development (the
launch profile sets it), when `Demo:Store` has another value, when a connection string is set together with `InMemory`,
when PostgreSQL is chosen and no container engine answers and no connection string is set, when the given database cannot
be used or has no workflow schema, and when an address is not one of this machine.

An address is refused when its host is anything but `localhost` or a loopback IP address (`loopback` and `localhost.` are
refused), and when it carries a user name, a path other than `/`, a query, a fragment, a scheme other than `http`, or
a second address after a `;`. The demo hands Kestrel the address rebuilt from what it parsed. A `Kestrel:Endpoints`
section with any endpoint in it is refused too: it would override both addresses without being checked.

Both apps answer 403 to a request whose `Origin` header is not the origin the request was sent to (`null` included), because nobody signs in and a page of another site could otherwise post a control call. A request without an `Origin` header passes, and so do the screens' own pages, their circuit socket and the API's own origin, at either loopback spelling.

## What the three hubs show

The screens serve three task hubs: `orders` (the start), `support` and `platform`.

### orders

| Workflow or entity | Shows |
|---|---|
| `OrderFulfilment` | Steps, a payment retried with backoff, `NewGuid()` as its idempotency key beside a [`HashAsync`](authoring-guide.md#global-steps-hashasync) order fingerprint, one hidden `Shipment` sub-workflow for each line, and compensation when a parcel cannot leave. |
| `Shipment` | A wait for the event `CarrierPickedUp`, with a timeout. |
| `ReturnAndRefund` | An approval for a refund above 100, with a timeout, the event `ReturnReceived`, and an entity called under a lock. |
| `Inventory` | A durable entity for each article, with the operations `get` and `restock`. |

The fingerprint is in the input of the `Notifications.Customer` step that confirms a shipped order. The history shows it
there and nowhere else.

The ending of an order id picks a failure: `-retry` makes the first charge fail, `-fail` makes the shipping fail.

Seeded instances:

- `demo-order-waiting` waits for its carrier. Open each of its two shipments from it (or show hidden instances in the
  list) and raise the event `CarrierPickedUp`, with a payload such as `{"carrier":"post"}`.
- `demo-order-fail` has been refunded and its items put back.
- `demo-return-approval` waits in the approval inbox, where you decide as `demo-user`. After an approval, raise
  `ReturnReceived` on it.

### support

| Workflow | Shows |
|---|---|
| `TicketEscalation` | A wait with a timeout that escalates, a durable timer and a custom status; a good one to suspend, resume and terminate. |
| `OnboardCustomer` | A start form built from an input schema, and the sub-workflow `WelcomeCustomer`, which stays visible in the list. |

`demo-ticket-open` is escalated after two minutes and waits for the event `Acknowledged`, such as `{"by":"sam"}`.
`demo-onboarding` has completed. Both are tagged.

### platform

| Workflow | Shows |
|---|---|
| `NightlyReconciliation` | Parallel steps, an execution deadline, `GetVersion` and continue-as-new. |
| `PoisonedImport` | A run that fails the first time: rewind it, or run it again from an earlier step. |

`demo-reconciliation` waits for its next night, and `demo-import` has failed. The import remembers in memory that a batch
has failed once, so after a restart on your own database the first rewind of an older failed import fails again.

The hub also has the [schedule](schedules.md) `demo-reconciliation-daily`, which starts `NightlyReconciliation` once a
day, first a day after it was created. Open **Schedules** to trigger, pause or change it. One scheduler runs for each
hub.

## Reading the code

`samples/Web/WorkflowDemo/Program.cs` is
divided into `#region`s, one name for each purpose. A name appears where services are registered and, where there is
something to map or resolve, again after `Build()`.

| Region | What is in it |
|---|---|
| `demo-configuration` | The demo's settings, the Development check and the addresses. |
| `workflow-database` | The choice between a container and your database; the in-memory store has neither. |
| `workflow-store` | One store for each task hub: PostgreSQL or in-memory. |
| `workflow-client` | One client for each hub. |
| `workflow-worker` | One worker for each hub, with its workflows, steps and entities. |
| `workflow-approvals` | Who may decide, the approval notices and the approval routes. |
| `workflow-maintenance` | The store maintenance of each hub. |
| `workflow-api` | The REST API and the admin routes. |
| `workflow-schedules` | The scheduler of each hub and the schedule routes. |
| `workflow-observability` | Telemetry. |
| `workflow-health` | The health checks. |
| `workflow-demo-seed` | The seeded instances. |
| `workflow-ui` | The second web app: shell, screens and approval inbox. |

The demo runs the API and the workers in one process for convenience; a deployment usually
[runs them apart](index.md#two-independently-run-processes-not-one). The screens have a web app of their own because the
shell would answer an API `404` with one of its pages.
