# Workflow demo

`samples/Web/WorkflowDemo`
runs the workflow product end to end on your machine, with a small online shop as the scenario. One process holds two web
apps: one serves the [REST API](rest-api-and-clients.md) of three task hubs and runs their workers, the other serves the
[workflow screens](../ui/workflow-screens.md) and calls the first. The data is in PostgreSQL, or in the memory of the
process if you [start it without a database](#start-it-without-a-database). Every step is a fake that calls nothing
outside the process. Only the opt-in [chat approval](#approve-from-slack-or-teams) and the opt-in
[RabbitMQ sample](#consume-and-publish-with-rabbitmq) call a service outside.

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
`postgres:16-alpine` container, applies the `core`, `workflow` and `dashboards` scripts to it and removes it when you stop
the demo.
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

## Approve from Slack or Teams

The demo can post the approval of a return as a card in Slack or Teams and take the decision from its buttons. It is off
unless `Demo:Chat:Slack` or `Demo:Chat:Teams` is set. Set up the app as the [Slack](collaboration-slack.md) or
[Teams](collaboration-teams.md) page says, then give the demo the connection, the destination and the chat users who
stand for demo users. For Slack:

```bash
export Connections__slack__Type=slack
export Connections__slack__BaseAddress=https://slack.com/api/
export Connections__slack__Auth__Kind=Bearer
export Connections__slack__Auth__Token=secret:env:SLACK_BOT_TOKEN
export Connections__slack__SigningSecret=secret:env:SLACK_SIGNING_SECRET
export Demo__Chat__Slack__TeamId=T0123456789
export Demo__Chat__Slack__Channel=C0123456789
export Demo__Chat__Slack__Users__U0123456789=sam
dotnet run --project samples/Web/WorkflowDemo
```

For Teams, declare a `teamsbot` connection named `teamsbot` and set `Demo:Chat:Teams:TenantId`,
`Demo:Chat:Teams:ConversationId` and `Demo:Chat:Teams:Users:<Microsoft Entra ID object id>`.

The card is for the group `returns-approvers`. A decision from it is recorded under the demo user of the chat user, and
a chat user who is not listed decides nothing. The screens still decide as `demo-user`.

Slack and Teams call from the internet, so they need a tunnel. Point it at `Demo:Chat:Url`, by default
`http://localhost:5282`, which serves the two callback addresses and answers 404 to everything else:
`{tunnel}/v1/api/chat/slack` and `{tunnel}/v1/api/chat/teams`. The demo answers the host names in `AllowedHosts` only,
so let the tunnel send `localhost` as the host, or add its name there.

> [!CAUTION]
> Never point a tunnel at the API or the screens. They ask for no sign-in, so anyone who finds the tunnel could control
> every workflow.

A tunnel that records requests keeps the token of a Teams click, with which anyone can decide as a listed user until it
expires. See [protect the routes](collaboration-approvals.md#5-protect-the-routes).

## Consume and publish with RabbitMQ

With a connection named `rabbitmq` the demo onboards a customer for each message on the queue `demo.customers`, and that
onboarding ends by publishing the new account to the queue `demo.onboarded`. An onboarding started from the screens
publishes nothing. The demo starts no broker and declares no queue: create `demo.customers`, `demo.customers.dead` and
`demo.onboarded` as durable queues on a broker of your own. For a local broker without TLS:

```bash
export Connections__rabbitmq__Type=rabbitmq
export Connections__rabbitmq__Host=localhost
export Connections__rabbitmq__Tls=false
export Connections__rabbitmq__Auth__UserName=guest
export Connections__rabbitmq__Auth__Password=secret:env:RABBITMQ_PASSWORD
export Demo__RabbitMq__AllowPlaintext=true
dotnet run --project samples/Web/WorkflowDemo
```

Then publish a message to `demo.customers` with a message id and the body
`{"name":"Ada","email":"ada@example.com"}`. The message id names the instance, so the same message onboards once. A
message without one goes to `demo.customers.dead`. [Messaging with RabbitMQ](messaging.md) says what the consumer
guarantees.

## Settings

| Setting | Default | What it does |
|---|---|---|
| `Demo:Store` | `PostgreSql` | Where the data is kept: `PostgreSql` or `InMemory`, in any case. Blank means `PostgreSql`. |
| `Demo:PostgreSql:ConnectionString` | empty | The database to use; empty starts a container. Must be empty with `InMemory`. |
| `Demo:Seed` | `true` | Starts a few instances at startup, each only when no instance has its id yet. |
| `Demo:Api:Url` | `http://localhost:5280` | Where the API listens. A plain `http` address of this machine only: the host is `localhost` or a loopback IP address. |
| `Demo:Ui:Url` | `http://localhost:5281` | Where the screens listen, with the same restriction. |
| `Demo:Chat:Url` | `http://localhost:5282` | Where the chat callbacks listen, with the same restriction and a port of its own. |
| `Demo:Chat:Slack:TeamId`, `:Channel` | none | The workspace whose users may decide, and where the card is posted. |
| `Demo:Chat:Slack:Users:<user id>` | none | The demo user that a Slack user stands for. |
| `Demo:Chat:Teams:TenantId`, `:ConversationId` | none | The tenant whose users may decide, and where the card is posted. |
| `Demo:Chat:Teams:Users:<object id>` | none | The demo user that a Teams user stands for. |
| `Demo:Chat:Slack:Connection`, `Demo:Chat:Teams:Connection` | `slack`, `teamsbot` | The connection of the app. |
| `Demo:Terraform:BinaryPath` | none | A `terraform` or `tofu` program, as an absolute path; it turns on the `InfrastructureChange` sample. |
| `Demo:Terraform:PlanDirectory` | a folder in the local application data | Where the sample saves its plans, as an absolute path. |
| `Demo:RabbitMq:AllowPlaintext` | `false` | Allows a `rabbitmq` connection with `Tls` set to `false`. |
| `Observability:OtlpEndpoint` | none | Where to send telemetry over OTLP. |

The API also answers `/health`. The demo stops with a message that says why when the environment is not Development (the
launch profile sets it), when `Demo:Store` has another value, when a connection string is set together with `InMemory`,
when PostgreSQL is chosen and no container engine answers and no connection string is set, when the given database cannot
be used or has no workflow schema, when an address is not one of this machine, when a chat service is set only in part,
and when `Demo:Chat:Url` has the port of another address.

An address is refused when its host is anything but `localhost` or a loopback IP address (`loopback` and `localhost.` are
refused), and when it carries a user name, a path other than `/`, a query, a fragment, a scheme other than `http`, or
a second address after a `;`. The demo hands Kestrel the address rebuilt from what it parsed. A `Kestrel:Endpoints`
section with any endpoint in it is refused too: it would override both addresses without being checked.

Both apps answer 403 to a request whose `Origin` header is not the origin the request was sent to (`null` included), because nobody signs in and a page of another site could otherwise post a control call. A request without an `Origin` header passes, and so do the screens' own pages, their circuit socket and the API's own origin, at either loopback spelling.

## Dashboards

With the container the demo started, the screens also have **Dashboards**, at `http://localhost:5281/dashboards`, under
the same sign-in. The list holds the starter dashboard **Workflow overview**: what runs now, what failed and what was done
in the last day, for the hub that the **Scope** choice names. Edit it, copy it or make another; dashboards are kept in the
same database. On your own database and without a database the screens have no dashboards.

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

The hub also shows [limits and fairness](limits.md). Charges and refunds run under the limit `payments`, at most 2 at a
time across all orders. Fairness is on with the keys `tenant-a` (weight 3) and `tenant-b` (weight 1): start an order with
one of them, then open **Limits** to see or change the values. The demo lets the caller choose the key so that the start
form can offer it. A real host [sets the key itself](limits.md#fairness-keys).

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

With `Demo:Terraform:BinaryPath` set, the hub has the workflow `InfrastructureChange` too: it plans a configuration that
holds one `terraform_data` resource, waits for an approval that names the hash of the plan, and applies that plan. See
[Running Terraform and OpenTofu](terraform.md).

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
| `demo-dashboards` | The dashboard screens, their PostgreSQL store, the workflow data they read and the starter dashboard. |
| `workflow-client` | One client for each hub. |
| `workflow-worker` | One worker for each hub, with its workflows, steps and entities. |
| `workflow-terraform` | The opt-in plan, approve and apply sample. |
| `workflow-approvals` | Who may decide, the approval notices, the approval routes and the opt-in chat approval. |
| `workflow-maintenance` | The store maintenance of each hub. |
| `workflow-api` | The REST API and the admin routes. |
| `workflow-schedules` | The scheduler of each hub and the schedule routes. |
| `workflow-limits` | The limit and fairness routes. |
| `workflow-observability` | Telemetry. |
| `workflow-health` | The health checks. |
| `workflow-demo-seed` | The seeded instances. |
| `workflow-ui` | The second web app: shell, screens and approval inbox. |

The demo runs the API and the workers in one process for convenience; a deployment usually
[runs them apart](index.md#two-independently-run-processes-not-one). The screens have a web app of their own because the
shell would answer an API `404` with one of its pages.
