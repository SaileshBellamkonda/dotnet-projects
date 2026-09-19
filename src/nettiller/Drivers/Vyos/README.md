# GoldBull.NetTiller.Drivers.Vyos

NetTiller driver for VyOS.

## Install

```shell
dotnet add package GoldBull.NetTiller.Drivers.Vyos
```

## Usage

```csharp
builder.Services
    .AddNetTiller("NetTiller")
    .ConfigureDrivers(static drivers => drivers.AddVyosDriver())
    .UseSshProtocol("NetTiller:Ssh")
    .UseTextExtractTemplates(static templates => templates.AddVyosTemplates());   // to parse output
```

Device types: `vyos`, `vyatta_vyos`, `brocade_vyos`. `RemoveVyosDriver` takes the driver out again.

## Platform notes

- VyOS has a candidate configuration: pass `ConfigOptions.CommitAfter`, or the change is refused.
- `ConfigOptions.SaveAfter` keeps the committed configuration after a restart.
- SSH only.

The parsing templates are converted from a community template collection; the package includes the
third-party notice.

## You also need

- `GoldBull.NetTiller.Core` and `GoldBull.NetTiller.Profiles` (installed as dependencies).
- A protocol: `GoldBull.NetTiller.Protocol.Ssh`.
- To parse output: `GoldBull.NetTiller.Templates.TextExtract`.

## Documentation

[Driver catalogue (including how far each platform is verified)](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/nettiller/07-driver-catalogue.md)
