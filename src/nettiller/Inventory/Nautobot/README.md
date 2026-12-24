# GoldBull.NetTiller.Inventory.Nautobot

Lists the devices of a Nautobot server as a NetTiller inventory. `NautobotInventorySource` reads the Nautobot REST API,
and a device it cannot turn into an inventory entry is listed as skipped with the reason. `AddNautobotInventorySource`
registers it.

## Install

```shell
dotnet add package GoldBull.NetTiller.Inventory.Nautobot
```

## You also need

- `GoldBull.NetTiller.Core` and `GoldBull.NetTiller.Inventory` (installed as dependencies).
- A Nautobot server and an API token that may view devices, device types and what a device refers to: statuses,
  platforms, locations, roles, tags and IP addresses. A device whose status, or configured credential domain field, the
  token may not view is skipped as unreadable.
