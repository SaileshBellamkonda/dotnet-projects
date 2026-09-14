# GoldBull.NetTiller.Drivers.Frr

NetTiller driver for FRRouting, through its `vtysh` shell.

## Install

```shell
dotnet add package GoldBull.NetTiller.Drivers.Frr
```

## Usage

```csharp
builder.Services
    .AddNetTiller("NetTiller")
    .ConfigureDrivers(static drivers => drivers.AddFrrDriver())
    .UseSshProtocol("NetTiller:Ssh");
```

Device type: `frr`. `RemoveFrrDriver` takes the driver out again.

## Platform notes

- The driver expects the login to land in `vtysh`, not in a Linux shell.
- Configuration mode is `configure terminal`; `ConfigOptions.SaveAfter` saves with `write memory`.
- A change that a daemon refuses fails the send, and a daemon that cannot write its file fails the save.
- SSH only.
- This package has no parsing templates.

## You also need

- `GoldBull.NetTiller.Core` and `GoldBull.NetTiller.Profiles` (installed as dependencies).
- A protocol: `GoldBull.NetTiller.Protocol.Ssh`.

## Documentation

[Driver catalogue (including how far each platform is verified)](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/nettiller/07-driver-catalogue.md)
