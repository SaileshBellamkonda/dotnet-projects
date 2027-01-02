# LogMgmt samples

Each folder is a sample with a README of its own.

A sample that stores data in PostgreSQL uses `Sample:PostgreSql:ConnectionString` when it is set. Otherwise it starts a
container, applies the schema and removes the container at the end, which needs a container engine.

| Sample | What it shows |
|--------|---------------|
| [IngestService](IngestService/README.md) | The smallest log service: gRPC ingestion with an API key, stored in PostgreSQL. |
| [SerilogWorker](SerilogWorker/README.md) | A worker that sends structured logs with sensitive values masked before they leave the process. |
| [SearchPortal](SearchPortal/README.md) | Search routes and screens in one host, two users who see different things, and the query audit. |
| [ExportForwarder](ExportForwarder/README.md) | Export of stored entries to a small stand-in OpenTelemetry collector. |
| [RetentionAndHolds](RetentionAndHolds/README.md) | Monthly retention, a legal hold and what it keeps. |
| [TamperEvidence](TamperEvidence/README.md) | Signed checkpoints: publish, verify, alter a row and see verification fail. |
| [CustomStore](CustomStore/README.md) | Your own log store behind the same log service. |

`Database` is not a sample: it is the code the samples share to find or start their PostgreSQL database.
