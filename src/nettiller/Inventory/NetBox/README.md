# GoldBull.NetTiller.Inventory.NetBox

Lists the devices of a NetBox server as a NetTiller inventory. `NetBoxInventorySource` reads the NetBox REST API, and a
device it cannot turn into an inventory entry is listed as skipped with the reason.

## Install

```shell
dotnet add package GoldBull.NetTiller.Inventory.NetBox
```

## You also need

- `GoldBull.NetTiller.Core` and `GoldBull.NetTiller.Inventory` (installed as dependencies).
- A NetBox server and an API token that may read devices and device types.
