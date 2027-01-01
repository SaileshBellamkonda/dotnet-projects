# RetentionAndHolds

Monthly retention of stored entries with a legal hold: what is dropped, what the hold keeps, and what happens after its
release. See [retention and legal holds](../../../docs/guide/logmgmt/retention.md).

## Run

```bash
dotnet run --project samples/LogMgmt/RetentionAndHolds
```

It needs a container engine. **Retention deletes for good**, so with your own database
(`Sample:PostgreSql:ConnectionString`) the sample refuses to start unless you also pass `--Sample:AllowDrop=true`. It then
drops every month older than the previous one that no hold covers, your entries included.

## What you see

The sample creates partitions for past months, writes entries into them for two applications, places a hold on one
application for one month and runs the retention service with one month kept.

| Entry | With the hold | After the release |
|---|---|---|
| Shop, three months ago | kept | dropped |
| Billing, three months ago | kept | dropped |
| Shop, two months ago | dropped | dropped |
| Shop, this month | kept | kept |

The hold names the shop application, and yet the billing entry stays too: entries cannot be deleted one by one, so a hold
keeps the whole month. The history at the end lists what retention did and who did it.

The service runs at start of its host, which the sample stops again as soon as the month is gone; a real host leaves it
running. Give it a database login of its own there, as the guide shows, and start with `DryRun`.
