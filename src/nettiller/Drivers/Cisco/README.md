# GoldBull.NetTiller.Drivers.Cisco

NetTiller drivers for Cisco IOS and IOS XE, IOS XR, NX-OS and the ASA firewall.

## Install

```shell
dotnet add package GoldBull.NetTiller.Drivers.Cisco
```

## Usage

```csharp
builder.Services
    .AddNetTiller("NetTiller")
    .ConfigureDrivers(static drivers => drivers.AddCiscoDrivers())
    .UseSshProtocol("NetTiller:Ssh")
    .UseTextExtractTemplates(static templates => templates.AddCiscoTemplates());   // to parse output
```

| Add verb | Device types |
|---|---|
| `AddCiscoIosDriver` | `cisco_ios`, `cisco_xe`, `cisco_ioswlc` |
| `AddCiscoXrDriver` | `cisco_xr` |
| `AddCiscoNxosDriver` | `cisco_nxos` |
| `AddCiscoAsaDriver` | `cisco_asa` |

`AddCiscoDrivers` adds all four. Every add verb has a matching remove verb.

## Platform notes

- IOS, NX-OS and ASA apply configuration at once; `ConfigOptions.SaveAfter` saves it.
- IOS XR has a candidate configuration: pass `ConfigOptions.CommitAfter`, or the change is refused. It has no save.
- The IOS driver brings the command set for SCP file transfer.
- IOS log messages that a console session prints after the prompt or inside an echo do not fail a command. No
  logging setting of the device is changed.
- Telnet works with IOS, IOS XR and NX-OS, not with the ASA.

Templates can also be added per platform: `AddCiscoIosTemplates`, `AddCiscoXrTemplates`, `AddCiscoNxosTemplates`
and `AddCiscoAsaTemplates`.

The parsing templates are converted from a community template collection; the package includes the
third-party notice.

## You also need

- `GoldBull.NetTiller.Core` and `GoldBull.NetTiller.Profiles` (installed as dependencies).
- A protocol: `GoldBull.NetTiller.Protocol.Ssh` (or `GoldBull.NetTiller.Protocol.Telnet`).
- To parse output: `GoldBull.NetTiller.Templates.TextExtract`.

## Documentation

[Driver catalogue (including how far each platform is verified)](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/nettiller/07-driver-catalogue.md)
