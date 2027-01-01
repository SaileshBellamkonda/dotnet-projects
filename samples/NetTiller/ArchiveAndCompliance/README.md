# NetTiller configuration archive and compliance

- Captures the configuration of an in-memory Cisco IOS device into a Git archive, with secrets masked.
- Reports the drift against the previous version and against the intended configuration.
- Checks the latest version against the rule pack in `rules.json` and prints the report.

## Run

```bash
dotnet run --project samples/NetTiller/ArchiveAndCompliance
```

The exit code is 0 when every step behaved as expected.

## Needs

The .NET 10 SDK and Git 2.28 or later on the `PATH`. The archive is written to a temporary directory that is deleted on
exit.

Usage guide: [NetTiller](../../../docs/guide/nettiller/index.md).
