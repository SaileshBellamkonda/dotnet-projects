# LogMgmt: export

`POST /logmgmt/v1/exports` sends the entries that arrived in a time window to a receiver of OTLP over HTTP in JSON, such
as an OpenTelemetry Collector that forwards to a SIEM system.

## 1. Setting up

The database is at [logging script 00005](../database-setup.md#logging-script-00005-checkpoints). The host registers the
store and names the destinations. A caller names a destination, never an address.

```csharp
builder.Services.AddLogManagementPostgreSqlExport("logging");

LogMgmtApiOptions options = new();
options.Exports.Destinations["siem"] = new LogExportDestination { Url = new Uri("https://collector.example:4318/v1/logs") };
options.Exports.Destinations["siem"].Headers["Authorization"] = builder.Configuration["Export:Authorization"]!;
builder.Services.AddLogMgmtApi(options, builder.Environment);
```

The route exists only with a destination and the store. An address must use https; set `AllowInsecureHttp` for http, for
example for a collector on the same machine. Redirects are not followed, and header values are not logged.

| Option of `Exports` | Default | Meaning |
|---|---|---|
| `GracePeriod` | 15 minutes | How long before now an arrival window must end |
| `MaximumBatches` | 20 | Most batches one call sends |
| `TimeLimit` | 1 minute | No further batch starts after it |
| `RequestTimeout` | 30 seconds | Longest one request to the receiver may take |

The login of the store needs `SELECT` on `logging.logs` and `INSERT` on `logging.exports`.

## 2. Calling

A caller needs the scopes `logmgmt.read` and `logmgmt.export`. The export restricts to the applications of the caller,
redacts as search does and leaves exception text out for a caller without `logmgmt.read.sensitive`.

```http
POST /logmgmt/v1/exports
{ "destination": "siem", "receivedFrom": "2026-10-01T00:00:00Z", "receivedTo": "2026-10-02T00:00:00Z" }
```

`applicationIds`, `minimumLevel` and `cursor` are optional. The window is at most as long as the longest search range.

```json
{ "sent": 500, "rejections": [], "tooLarge": [], "more": true, "cursor": "..." }
```

While `more` is `true`, send the same request again with the `cursor`. When `failure` is set, the run stopped early and
the cursor continues after the last batch that was accepted and recorded. `ILogExportApiClient` is the typed client. A
caller can run one export at a time; a second one gets 409.

## 3. What arrives

Each entry is one OTLP log record with its time, the time the database received it as observed time, severity, the
message as body and, when they are valid, trace and span id. Attributes are `log.record.uid` with the entry id,
`goldbull.application.id`, `exception.stacktrace` and the properties.

## 4. Delivery

- Delivery is **at least once**. A lost answer or a batch that could not be recorded is sent again. Remove duplicates with
  `log.record.uid`.
- A batch holds at most 500 entries and 1 MiB. An entry that alone is larger is **never sent**: the cursor passes it.
  Its id is in `tooLarge` of the answer and in the query audit record that ends the call. Read it with
  `GET /logmgmt/v1/logs/{id}` if the receiver needs it.
- Responses 408, 429, 502, 503 and 504 and failed connections are tried up to four times, with the pause that the
  receiver asks for when it is at most 30 seconds. Every other answer than 200 stops the run, and so does a 200 that is
  not an OTLP response in JSON.
- Rejected records of a partial success are not sent again, as OTLP requires. The answer names the arrival range of the
  batch; export that range again to repeat it, the accepted records included.
- Entries are selected by the time they arrived, so consecutive windows cover entries that arrived late. A write
  transaction that runs longer than the grace period can be missed.
- Each batch is recorded in `logging.exports` with destination, arrival range, counts and caller. These records stay after
  [retention](retention.md) drops the entries. A month that was dropped before its export cannot be exported.

## 5. A collector

```yaml
receivers:
  otlp:
    protocols:
      http:
        endpoint: 0.0.0.0:4318
exporters:
  debug:
    verbosity: detailed
service:
  pipelines:
    logs:
      receivers: [otlp]
      exporters: [debug]
```

Replace `debug` with the exporter of your SIEM system.
