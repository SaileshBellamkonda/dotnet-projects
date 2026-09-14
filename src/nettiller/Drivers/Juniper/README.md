# GoldBull.NetTiller.Drivers.Juniper

NetTiller driver for Juniper Junos.

## Install

```shell
dotnet add package GoldBull.NetTiller.Drivers.Juniper
```

## Usage

```csharp
builder.Services
    .AddNetTiller("NetTiller")
    .ConfigureDrivers(static drivers => drivers.AddJuniperDriver())
    .UseSshProtocol("NetTiller:Ssh")
    .UseTextExtractTemplates(static templates => templates.AddJuniperTemplates());   // to parse output
```

Device types: `juniper_junos`, `juniper`. `RemoveJuniperDriver` takes the driver out again.

## Platform notes

- Junos has a shared candidate configuration. Pass `ConfigOptions.CommitAfter`: `SendConfigAsync` with default
  options is refused without it, so that lines are not left pending for a later commit by someone else.
- There is no save: a commit makes the configuration permanent.

The parsing templates are converted from a community template collection; the package includes the
third-party notice.

## You also need

- `GoldBull.NetTiller.Core` and `GoldBull.NetTiller.Profiles` (installed as dependencies).
- A protocol: `GoldBull.NetTiller.Protocol.Ssh` (or `GoldBull.NetTiller.Protocol.Telnet`).
- To parse output: `GoldBull.NetTiller.Templates.TextExtract`.

## Documentation

[Driver catalogue (including how far each platform is verified)](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/nettiller/07-driver-catalogue.md)
