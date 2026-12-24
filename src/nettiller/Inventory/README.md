# GoldBull.NetTiller.Inventory

Works with several device inventories at once. `CompositeDeviceInventorySource` merges sources in priority order and
`CachedDeviceInventorySource` keeps a listing for a while. `IDeviceLifecycleSource` is the contract of the sources that
supply the end-of-support dates of hardware models.

A source that reads an inventory server can be built on `InventoryRestReader`, `InventoryDeviceOptions` and
`InventoryDeviceMapper`, which turns the devices of a server into entries, and `InventoryVerbOptions`, as the NetBox and
Nautobot sources are. A lifecycle source that reads a server gives `InventoryHardwareNoticeMapper` its notices, and
`InventoryServerOptionsValidator<TOptions>` checks options that have only the settings of the server.

## Install

```shell
dotnet add package GoldBull.NetTiller.Inventory
```

## You also need

- `GoldBull.NetTiller.Core` (installed as a dependency).
- At least one inventory source, for example the file or configuration source of `NetTiller.Core`.
