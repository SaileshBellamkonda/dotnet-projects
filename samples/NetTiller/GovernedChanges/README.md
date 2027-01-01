# NetTiller governed changes

- A command policy that refuses one change outright and asks for approval of another.
- An approval callback that decides by the role of the caller.
- A dry run that plans a change and writes nothing.
- The session write gate, which also judges what a held session writes.
- A hash-chained audit file, printed and verified at the end.

The device is the in-memory device of `NetTiller.Testing`, with a small driver for its command language.

## Run

```bash
dotnet run --project samples/NetTiller/GovernedChanges
```

The exit code is 0 when every step behaved as expected.

## Needs

The .NET 10 SDK. The audit file is written to a temporary directory that is deleted on exit.

Usage guide: [NetTiller](../../../docs/guide/nettiller/index.md).
