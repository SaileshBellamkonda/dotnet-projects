# GoldBull.NetTiller.Inventory.Nautobot

Lists the devices of a Nautobot server as a NetTiller inventory. `NautobotInventorySource` reads the Nautobot REST API,
and a device it cannot turn into an inventory entry is listed as skipped with the reason.

`NautobotLifecycleSource` reads the end-of-support dates that the Device Lifecycle app of the server holds, for the
hardware lifecycle report. `AddNautobotInventorySource` and `AddNautobotLifecycleSource` register the two.

## Install

```shell
dotnet add package GoldBull.NetTiller.Inventory.Nautobot
```

## You also need

- `GoldBull.NetTiller.Core` and `GoldBull.NetTiller.Inventory` (installed as dependencies).
- A Nautobot server and an API token that may view devices, device types and what a device refers to: statuses,
  platforms, locations, roles, tags and IP addresses. A device whose status, or configured credential domain field, the
  token may not view is skipped as unreadable.
- For lifecycle dates, the Device Lifecycle app (`nautobot-device-lifecycle-mgmt`) on that server and a token that may
  view its hardware notices, device types and manufacturers.

The source starts only with `AllowedHosts` or `AllowAnyHost`, because whoever edits the server chooses where device
credentials are sent. A read-only token is enough.

## Documentation

[Inventory](https://saileshbellamkonda.github.io/dotnet-projects/nettiller/20-inventory.html)
