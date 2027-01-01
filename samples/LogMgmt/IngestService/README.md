# IngestService

The smallest log service: applications send entries over gRPC, the service checks their API key and stores the entries in
PostgreSQL. An entry is stored under the application of the key, whatever the caller claims.

## Run

A container engine must answer, unless you give a database with the schema applied, see the
[database setup](../../../docs/guide/database-setup.md).

```bash
dotnet run --project samples/LogMgmt/IngestService -- --environment Development
```

Settings, as `--name=value` or environment variables:

| Setting | Meaning |
|---|---|
| `Sample:PostgreSql:ConnectionString` | Your own database. Without it the sample starts a container and removes it at the end. |
| `Sample:ApiKeys:<application id>` | The key of an application. Give it in a secret store or the environment, never in a file you commit. |
| `urls` | Where to listen, `http://127.0.0.1:5080` by default. |

Only with `--environment Development`, on loopback addresses and without a configured key, the sample makes a key at
start and prints it. In every other case a configured key is required.

## What you see

```text
Development key of application 11111111-2222-3333-4444-555555555555: 0f3c...
The log service listens on http://127.0.0.1:5080/
```

Send an entry with any gRPC client, with the key in the `x-api-key` header, for example from a Serilog application that
uses [GoldBull.LogMgmt.Serilog](../../../docs/guide/logmgmt/index.md). A call without a known key gets
`Unauthenticated`; a call that names another application gets `PermissionDenied`.

The connection here is plain HTTP on this machine. Between machines, use TLS.
