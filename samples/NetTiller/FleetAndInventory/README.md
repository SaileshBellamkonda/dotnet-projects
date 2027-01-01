# NetTiller fleet and inventory

Lists the devices of a configuration inventory source and runs `show version` on all of them with the `FleetRunner`,
two at a time. Each device has its own result; one device of the inventory cannot be reached, to show how a failure is
reported without stopping the others. The devices are in memory.

## Run

```bash
dotnet run --project samples/NetTiller/FleetAndInventory
```

The exit code is 0 when every step behaved as expected.

## Needs

The .NET 10 SDK.

Usage guide: [NetTiller](../../../docs/guide/nettiller/index.md).
