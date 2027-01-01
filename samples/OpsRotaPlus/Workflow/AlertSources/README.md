# AlertSources

Alertmanager and Grafana deliveries on the [webhook receiver](../../../../docs/guide/opsrotaplus/alert-sources.md#hooks),
with the intake that turns them into alerts and starts their escalation. SMS goes to a stand-in that writes to the log.

## What it shows

- Two hooks, each with the way its sender proves itself: a token for Alertmanager, a signature for Grafana.
- Routing: a rule sends the alerts labelled `team: db` to the database group, the rest go to the platform group.
- Deduplication: a second delivery of the same group updates its alert and pages nobody again.
- Recovery: a resolved delivery resolves the alert and ends its escalation.

## How to run

With a container engine (Docker or a compatible one), from the root of the repository, choose a secret for each hook and
start the sample:

```bash
export OPSROTAPLUS_ALERTMANAGER_TOKEN="$(openssl rand -hex 32)"
export OPSROTAPLUS_GRAFANA_SECRET="$(openssl rand -hex 32)"
dotnet run --project samples/OpsRotaPlus/Workflow/AlertSources
```

It listens on `http://localhost:5292`. The authorization of the workflow API is off, of which only the webhooks are
served, so the sample starts in the Development environment only and listens on loopback only. A real host uses HTTPS.

In a second terminal with the same two variables, deliver the [example payloads](payloads):

```bash
url=http://localhost:5292/v1/api/alertsources/webhooks
payloads=samples/OpsRotaPlus/Workflow/AlertSources/payloads

curl "$url/alertmanager" -H "Authorization: Bearer $OPSROTAPLUS_ALERTMANAGER_TOKEN" \
  -H "Content-Type: application/json" --data-binary @$payloads/alertmanager-firing.json

timestamp=$(date +%s)
signature=$( { printf '%s:' "$timestamp"; cat $payloads/grafana-firing.json; } \
  | openssl dgst -sha256 -hmac "$OPSROTAPLUS_GRAFANA_SECRET" -hex | sed 's/^.* //')
curl "$url/grafana" -H "Content-Type: application/json" -H "X-Grafana-Alerting-Timestamp: $timestamp" \
  -H "X-Grafana-Alerting-Signature: $signature" --data-binary @$payloads/grafana-firing.json
```

Then send `alertmanager-firing-again.json` and `alertmanager-resolved.json` the way of the first.

| Request | Shows |
|---|---|
| `GET /alerts` | the alerts, with their group, status, severity and number of source alerts |
| `GET /sent` | the texts that would have gone out |

| Setting | What it does | Default |
|---|---|---|
| `Sample:Url` | where the sample listens; a loopback http address | `http://localhost:5292` |
| `Sample:LevelDelaySeconds` | how long an alert waits before the person on call is texted | `10` |
| `Sample:PostgreSql:ConnectionString` | a database of your own, with the `core`, `opsrotaplus` and `workflow` scripts applied ([Database setup](../../../../docs/guide/database-setup.md)) | a container |

## What you see

The database alert appears in `Database on call` and `+15555550102` is texted. The second delivery changes the number of
source alerts to two. The resolved delivery marks it `Resolved`. The Grafana alert goes to `Platform on call`. The
receiver answers `202` before the alert exists, so ask `/alerts` again if it is not there at once. The same body sent
twice within five minutes is counted once by the Alertmanager hook.
