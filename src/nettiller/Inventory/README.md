# GoldBull.NetTiller.Inventory

Works with several device inventories at once. `CompositeDeviceInventorySource` merges sources in priority order and
`CachedDeviceInventorySource` keeps a listing for a while. `IDeviceLifecycleSource` is the contract of the sources that
supply the end-of-support dates of hardware models.

A source that reads an inventory server can be built on `InventoryRestReader`, `InventoryDeviceOptions` and
`InventoryDeviceMapper`, which turns the devices of a server into entries, and `InventoryVerbOptions`, as the NetBox and
Nautobot sources are. A lifecycle source that reads a server gives `InventoryHardwareNoticeMapper` its notices, and
`InventoryServerOptionsValidator<TOptions>` checks options that have only the settings of the server.

## Merging and credentials

The composite takes each field of a merged device from the first source that has it, with one exception. The
credential domain, the port and the device type come from a later source only when its entry names the host that the
device is listed with. Otherwise, whoever can edit an earlier source could give a device the name of another one and
have that device's credentials sent to a host of their choice. A source that assigns credential domains but knows
another address for a device therefore does not supply them. Different hosts are listed as a merge conflict.

## Install

```shell
dotnet add package GoldBull.NetTiller.Inventory
```

## You also need

- `GoldBull.NetTiller.Core` (installed as a dependency).
- At least one inventory source, for example the file or configuration source of `NetTiller.Core`.

## Documentation

[Inventory](https://saileshbellamkonda.github.io/dotnet-projects/nettiller/20-inventory.html)
