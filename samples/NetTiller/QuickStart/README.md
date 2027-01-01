# NetTiller quick start

Registers NetTiller, connects to a device, runs `show version` and parses the output into fields.
The device is in memory and is reached over the loopback transport of `samples/NetTiller/ThirdPartyExtension`, so nothing is sent
over a network.

## Run

```bash
dotnet run --project samples/NetTiller/QuickStart
```

The exit code is 0 when every step behaved as expected.

## Needs

The .NET 10 SDK.

Usage guide: [NetTiller](../../../docs/guide/nettiller/index.md).
