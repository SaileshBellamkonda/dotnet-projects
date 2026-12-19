# GoldBull.NetTiller.Drivers.Huawei

NetTiller drivers for Huawei VRP and VRPv8.

**Experimental**: the commands and the expected device output come from documentation and scripted simulators and have not been verified on a real device.
They stay experimental until they are tested and their device output is captured in a lab built with CloudLabBox UNL and checked with the sample application. A later minor release then ends the status.

## Install

```shell
dotnet add package GoldBull.NetTiller.Drivers.Huawei
```

## Usage

The assembly is marked `[Experimental]`: code that uses the package gets the error `GBNP0001` until you opt in, either for
the project (`<NoWarn>$(NoWarn);GBNP0001</NoWarn>`) or around the calls (`#pragma warning disable GBNP0001`). The default verbs of the
umbrella package `GoldBull.NetTiller.Drivers` do not add this package. See
[experimental drivers](https://saileshbellamkonda.github.io/dotnet-projects/nettiller/07b-platform-notes-and-experimental-drivers.html#74-experimental-drivers).

```csharp
#pragma warning disable GBNP0001 // The package is experimental.
builder.Services
    .AddNetTiller("NetTiller")
    .ConfigureDrivers(static drivers => drivers.AddHuaweiDrivers())
    .UseSshProtocol("NetTiller:Ssh")
    .UseTextExtractTemplates(static templates => templates.AddHuaweiTemplates());   // to parse output
#pragma warning restore GBNP0001
```

| Add verb | Device types |
|---|---|
| `AddHuaweiDriver` | `huawei`, `huawei_vrp` |
| `AddHuaweiVrpv8Driver` | `huawei_vrpv8` |

`AddHuaweiDrivers` adds both. Every add verb has a matching remove verb.

## Platform notes

- VRP applies configuration at once; `ConfigOptions.SaveAfter` saves it.
- VRPv8 holds changes until they are committed: pass `ConfigOptions.CommitAfter`, or the change is refused.
- Telnet works with VRP (`huawei`, `huawei_vrp`), not with VRPv8.

The parsing templates are converted from a community template collection; the package includes the
third-party notice.

## You also need

- `GoldBull.NetTiller.Core` and `GoldBull.NetTiller.Profiles` (installed as dependencies).
- A protocol: `GoldBull.NetTiller.Protocol.Ssh` (or `GoldBull.NetTiller.Protocol.Telnet`).
- To parse output: `GoldBull.NetTiller.Templates.TextExtract`.

## Documentation

[Driver catalogue (including how far each platform is verified)](https://saileshbellamkonda.github.io/dotnet-projects/nettiller/07a-driver-catalogue.html)
