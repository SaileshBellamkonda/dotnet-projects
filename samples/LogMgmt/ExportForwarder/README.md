# ExportForwarder

Exports stored log entries over OTLP/HTTP through the export route of the log API, to a small stand-in for an
OpenTelemetry Collector that runs in the same process. See [export](../../../docs/guide/logmgmt/export.md).

## Run

It needs a container engine unless you give a database with the schema applied (`Sample:PostgreSql:ConnectionString`).
With your own database it exports what arrived there in the last hour, to the stand-in on this machine.

```bash
dotnet run --project samples/LogMgmt/ExportForwarder
```

## What you see

```text
Exported 3 entries to 'collector'.
The collector received 3 records:
  Order 1001 placed [log.record.uid=..., goldbull.application.id=...]
  Order 1002 failed [...]
  Payment 7 accepted [..., cardNumber=***]
```

- The card number is masked, because the host names that property in its redaction settings.
- The failed order arrives without its exception text: the caller of the sample may not read sensitive data.
- The destination is named in the host, with its address and its `Authorization` header. A caller names the destination
  only.

The sample waits a grace period of a second before it exports. Keep the default of minutes where others write, and use
https for a collector on another machine. To try a real collector, change the destination to its address; the
[guide](../../../docs/guide/logmgmt/export.md#5-a-collector) has a configuration for one.
