# ApiClientCli

The typed API client from a command line. It references `GoldBull.OpsRotaPlus.Api.Client` alone and talks to a running
host.

## What it shows

- Making a client over your own `HttpClient` with `OpsRotaPlusApiClientFactory.Create`, and adding the bearer token.
- Reading who is on call, and opening, listing, acknowledging and resolving alerts.
- That a refused request is an answer with a status code rather than an exception, and that alerts are listed in pages.

## How to run

You need a running [on-call service](../../../docs/guide/opsrotaplus/service.md), or a host of your own with the API,
and an access token of it with the `opsrotaplus.read` and `opsrotaplus.respond` scopes
([access](../../../docs/guide/opsrotaplus/service.md#access)). To acknowledge or resolve, the token's user has to be a
user of the rota. The [ConsoleHost](../ConsoleHost/README.md) sample does not issue tokens, so this client cannot call
it.

The token is read from the environment only, so that it stays out of the history of your shell. From the root of the
repository:

```bash
export Sample__Url="https://rota.example.com"
export Sample__Token="..."
dotnet run --project samples/OpsRotaPlus/ApiClientCli -- oncall
```

A plain `http` address is accepted for this machine only.

| Command | Does |
|---|---|
| `oncall` | shows who is on call in each assignment group |
| `alerts` | lists the alerts that are not resolved |
| `open <group-id> <dedup-key> <severity> <title>` | opens an alert; severity is `Low`, `Medium`, `High` or `Critical` |
| `ack <alert-id>` | acknowledges an alert |
| `resolve <alert-id>` | resolves an alert |

Opening an alert starts its escalation on a host that runs the escalation workflow, so people are paged.

## What you see

```text
$ ... -- open platform disk-full High "Disk almost full"
Opened: 0197c1c4-...
$ ... -- alerts
0197c1c4-...  High  Open  disk-full  Disk almost full
$ ... -- ack 0197c1c4-...
Acknowledged; it was Open.
```

The exit code is 0 when done, 1 when the host refused or was not reached, and 2 for a wrong command line or setting.
