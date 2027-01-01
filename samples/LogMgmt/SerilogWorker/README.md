# SerilogWorker

A worker that logs with Serilog and sends its own entries to a log service over gRPC. Email address, phone number and
card number are classified on the log methods, so they are masked where they are logged: the console, the network and
the database only ever get the masked text. See [redacting classified parameters](../../../docs/guide/logging.md).

## Run

Alone, it starts the [IngestService](../IngestService/README.md) sample in the same process, which needs a container
engine unless you give a database with the schema applied:

```bash
dotnet run --project samples/LogMgmt/SerilogWorker
```

Against a log service that is already running:

| Setting | Meaning |
|---|---|
| `Sample:LogService:Address` | Its address, for example `http://127.0.0.1:5080` |
| `Sample:LogService:ApiKey` | The key; give it in the environment, never in a file you commit |
| `Sample:LogService:ApplicationId` | The application of the key, `2b033518-9828-47e8-8fd7-5b21113465c1` by default |
| `Sample:PostgreSql:ConnectionString` | Without an address: your own database instead of a container |

## What you see

```text
[12:00:00 INF] Order 1001 received from j*******@example.com, phone ***********4477
...
Stored:
  Order 1001 received from "j*******@example.com", phone "***********4477"
```

Only the entries of the sample are sent, not those of the gRPC client, which logs too. Delivery is not guaranteed: a
batch that cannot be sent is reported by Serilog's `SelfLog` and lost.
