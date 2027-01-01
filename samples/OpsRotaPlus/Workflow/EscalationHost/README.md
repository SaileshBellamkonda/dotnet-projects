# EscalationHost

An alert that goes through the [escalation](../../../../docs/guide/opsrotaplus/escalation.md) levels until somebody
acknowledges it. A receiver inside the sample stands in for the SMS provider and the chat system, so nothing leaves your
machine.

## What it shows

- A worker with the OpsRotaPlus steps and the escalation workflow, and the alert service that starts it.
- Two levels: the person on call by SMS, then the team's chat channel, each after a delay.
- An acknowledgement that stops the levels that have not run.
- Your own adapters for the SMS and Slack contracts, which post to the receiver over HTTP.

## How to run

With a container engine (Docker or a compatible one), from the root of the repository:

```bash
dotnet run --project samples/OpsRotaPlus/Workflow/EscalationHost
```

The sample listens on `http://localhost:5291`. Its endpoints take no sign-in, so it listens on loopback only.
In a second terminal, open an alert:

```bash
curl -X POST http://localhost:5291/alerts -H "Content-Type: application/json" \
  -d '{"dedupKey":"disk-full:web-1","title":"Disk almost full on web-1"}'
```

| Request | Does |
|---|---|
| `POST /alerts` | opens an alert; the answer holds its `id` |
| `GET /alerts/{id}` | shows its status and what happened to it |
| `POST /alerts/{id}/acknowledge` | stands for the reply of the person paged |
| `GET /inbox` | shows what the receiver got |

| Setting | What it does | Default |
|---|---|---|
| `Sample:Url` | where the sample listens; a loopback http address | `http://localhost:5291` |
| `Sample:LevelDelaySeconds` | how long each level waits | `10` |
| `Sample:PostgreSql:ConnectionString` | a database of your own, with the `core`, `opsrotaplus` and `workflow` scripts applied ([Database setup](../../../../docs/guide/database-setup.md)) | a container |

## What you see

- After ten seconds the log shows an SMS for `+15555550101`, the person on call.
- Ten seconds later it shows a post to `#platform-oncall`. The alert ends `Unacknowledged`.
- Open another alert with a different `dedupKey` and acknowledge it after the SMS: nothing is posted to the team.

The sample repeats the levels no further and names no group of last resort. A real host sets `FallbackGroupId` and
`FallbackChannels`, see [when nobody answers](../../../../docs/guide/opsrotaplus/escalation.md#when-nobody-answers).
