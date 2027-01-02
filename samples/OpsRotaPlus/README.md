# OpsRotaPlus samples

Each folder is a sample with a README of its own.

| Sample | What it shows |
|--------|---------------|
| [RotaBasics](RotaBasics/README.md) | Groups, people, shifts, overrides and who is on call, with the libraries alone. |
| [ConsoleHost](ConsoleHost/README.md) | A host of your own with the screens: development sign-in, shift hand-over, calendar feeds, seeded data. |
| [ApiClientCli](ApiClientCli/README.md) | The typed API client from a command line: who is on call and the alerts of a running host. |
| [CustomNotifier](CustomNotifier/README.md) | Writing your own notification adapter, against a stand-in SMS gateway. |
| [EscalationHost](Workflow/EscalationHost/README.md) | An alert through the escalation levels to an acknowledgement, with a local receiver for SMS and chat. |
| [AlertSources](Workflow/AlertSources/README.md) | Alertmanager and Grafana deliveries: routing, deduplication, recovery and the escalation. |
| [TicketSla](Workflow/TicketSla/README.md) | SLA deadlines from a stand-in ticket system: the reminder, the new page and the hold. |
| [CustomSteps](Workflow/CustomSteps/README.md) | A workflow of your own over the steps: who is available, e-mail or SMS, and calls. |

`Database` is not a sample: it is the code the samples share to find or start their PostgreSQL database.

## Sample data for a running host

`sample-data.http` fills an empty OpsRotaPlus host with a rota, escalation levels, an SLA target, an override and one
open alert, so that the screens have something to show. Send its requests from an editor that runs `.http` files, such
as Visual Studio or Visual Studio Code with the REST Client extension.

## Before you start

1. A PostgreSQL database with the schema scripts and grants, and a host that starts. See
   `docs/guide/opsrotaplus/service.md` and `src/apps/OpsRotaPlus/Server/appsettings.Sample.json`.
2. A client of your OpenID Connect issuer for the screens, and the `Authentication` and `OpsRotaPlusApi` settings of the
   sample configuration.
3. An access token with the scopes `opsrotaplus.read`, `opsrotaplus.respond`, `opsrotaplus.manage` and
   `opsrotaplus.admin`.

In `sample-data.http`, set `@host` to the address of your host, `@token` to the token and `@yourUserId` to the value of
your token's `sub` claim (or of the claim your host is configured with). Do not commit a token.

## What to expect

- Send the requests from top to bottom: later ones use the ids that earlier ones return.
- Send them once. A second run is refused where a name or a shift already exists.
- The open alert escalates. With a mail server that does not exist, the delivery fails and the alert stays open, which
  is enough to try the screens. Never put real addresses or numbers into sample data.
- The hooks and the failure group of the host need real ids. Put the id of the `Database` assignment group and of the
  `Database leads` group into your settings and restart the host, as described in the service guide.

Then open `/opsrotaplus` on your host and sign in.
