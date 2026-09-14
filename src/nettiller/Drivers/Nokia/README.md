# GoldBull.NetTiller.Drivers.Nokia

NetTiller driver for Nokia SR Linux.

## Install

```shell
dotnet add package GoldBull.NetTiller.Drivers.Nokia
```

## Usage

```csharp
builder.Services
    .AddNetTiller("NetTiller")
    .ConfigureDrivers(static drivers => drivers.AddNokiaDriver())
    .UseSshProtocol("NetTiller:Ssh");
```

Device type: `nokia_srl`. `RemoveNokiaDriver` takes the driver out again.

## Platform notes

- SR Linux has a candidate configuration: pass `ConfigOptions.CommitAfter`, or the change is refused.
- `ConfigOptions.SaveAfter` saves the startup configuration.
- Every session stages in a candidate of its own (`nettiller-<id>`), so sessions of one account do not commit or discard each other's lines. A connection lost with lines staged leaves its candidate; the driver clears such candidates when the router holds no more.
- SSH only.
- This package has no parsing templates.

## You also need

- `GoldBull.NetTiller.Core` and `GoldBull.NetTiller.Profiles` (installed as dependencies).
- A protocol: `GoldBull.NetTiller.Protocol.Ssh`.

## Documentation

[Driver catalogue (including how far each platform is verified)](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/nettiller/07-driver-catalogue.md)
