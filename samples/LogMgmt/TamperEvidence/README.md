# TamperEvidence

Signed checkpoints over stored log entries: the entries are sealed, the checkpoints are published and verified, then a row
is altered and verification reports it. See [signed checkpoints](../../../docs/guide/logmgmt/checkpoints.md).

## Run

```bash
dotnet run --project samples/LogMgmt/TamperEvidence
```

It needs a container engine and takes about a minute, the shortest window a checkpoint can cover. With your own database
(`Sample:PostgreSql:ConnectionString`) it refuses to start unless you also pass `--Sample:AllowTamper=true`: it alters an
entry, and it leaves checkpoints signed with a key that it throws away. Use only a database that you will throw away.

## What you see

```text
Waiting for the window of the entries to close, about a minute.
Published 2 signed checkpoints.
Before the change: intact
Someone who owns the database changes 'Payment 7 of 100.00 approved'.
After the change: ALTERED
  RowsAltered in checkpoint 2, logs_...
```

The number of checkpoints and the month depend on when you run it. To alter the row, the sample switches off the trigger
that refuses changes, which takes the rights of the table's owner. The trigger does not stop such a person; the signed
checkpoints show what they did.

A real host keeps the private key where the database cannot read it, publishes to a place that the database's owner cannot
write, keeps the default window and verifies with `goldbull-db verify-logs`, as the guide shows.
