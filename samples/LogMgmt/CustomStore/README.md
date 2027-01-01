# CustomStore

Your own log store behind the same gRPC log service. The service needs one thing of a store, `ILogRepository`: write one
entry, or a batch. Here the store is plain files. See [hosting the log service](../../../docs/guide/logmgmt/index.md).

## Run

No database and no container engine.

```bash
dotnet run --project samples/LogMgmt/CustomStore
```

`Sample:Store:Directory` keeps the files in a folder of yours; without it they go to a temporary folder that the sample
removes at the end.

## What you see

The sample sends three entries of two applications to itself, as a client would, and shows the files:

```text
11111111-2222-3333-4444-555555555555/<day>.jsonl
  {"ApplicationId":"11111111-...","Message":"Order 1001 placed",...}
```

- The service has already checked each entry: required fields, lengths and dates. The store writes what it gets.
- Many requests write at once, so the store takes one at a time.
- A store for production has to think about what this one leaves out: several processes, a full disk, and searching.
  The search API needs a store of its own (`ILogQueryRepository`), and retention, checkpoints and export belong to the
  PostgreSQL store.
- The sample has no authorizer, so it believes every caller. [IngestService](../IngestService/README.md) shows API keys.
