# TicketSla

SLA deadlines from a ticket system. The [escalation](../../../../docs/guide/opsrotaplus/escalation.md#sla-deadlines)
asks the ticket system when the ticket of an alert is due, reminds the person who acknowledged the alert, and pages again
when the time has passed. The ticket system is a stand-in inside the sample, and SMS goes to its log.

## What it shows

- The four steps of [connecting a ticket system](../../../../docs/guide/opsrotaplus/escalation.md#connect-a-ticket-system):
  an `IOpsRotaPlusAlertDeadlineSource` on the worker, the ticket reference on the alert, `RefreshDeadlineAsync` when the
  ticket changes and `ResolveAsync` when it closes.
- A warning at 75% of the time, and a new escalation when the deadline passes.
- A ticket on hold, which keeps quiet.

## How to run

With a container engine (Docker or a compatible one), from the root of the repository:

```bash
dotnet run --project samples/OpsRotaPlus/Workflow/TicketSla
```

The sample listens on `http://localhost:5293`. Its endpoints take no sign-in, so it listens on loopback only.
In a second terminal, raise a ticket that is due in two minutes, and acknowledge its alert once the SMS has gone out:

```bash
curl -X POST http://localhost:5293/tickets -H "Content-Type: application/json" \
  -d '{"title":"Mail is not delivered","dueInSeconds":120}'
curl -X POST http://localhost:5293/tickets/INC-1001/acknowledge
```

| Request | Does |
|---|---|
| `POST /tickets` | raises a ticket and the alert for it |
| `GET /tickets/{id}` | shows the status of the alert and what happened to it |
| `POST /tickets/{id}/acknowledge` | acknowledges the alert as the person on call |
| `PUT /tickets/{id}` | changes the ticket, such as `{"dueInSeconds":300,"onHold":false}` or `{"onHold":true}` |
| `POST /tickets/{id}/close` | closes the ticket, which resolves the alert |
| `GET /sent` | shows the texts that would have gone out |

| Setting | What it does | Default |
|---|---|---|
| `Sample:Url` | where the sample listens; a loopback http address | `http://localhost:5293` |
| `Sample:LevelDelaySeconds` | how long an alert waits before the person on call is texted | `10` |
| `Sample:PostgreSql:ConnectionString` | a database of your own, with the `core`, `opsrotaplus` and `workflow` scripts applied ([Database setup](../../../../docs/guide/database-setup.md)) | a container |

## What you see

For the ticket above: a text after ten seconds, a reminder after about ninety, and at two minutes the alert is `Open`
again and the person on call is texted once more. The history holds `DeadlineReminder` and `DeadlinePassed`.

The sample reads the deadline every second, so that you can watch it pass. A real host leaves
`SlaRecheckInterval` at its five minutes and calls `RefreshDeadlineAsync` when a ticket changes.
