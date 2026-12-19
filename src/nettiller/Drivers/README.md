# GoldBull.NetTiller.Drivers

All NetTiller device drivers in one package. It installs the 11 vendor packages (Arista, Cisco, Fortinet, FRRouting,
Huawei, Juniper, Linux, MikroTik, Nokia, Palo Alto Networks and VyOS) and adds or removes them, the experimental one
excepted, with one call. Choose it
for a mixed fleet; to keep an application small, reference only the vendor packages you need.

**Experimental** (Huawei drivers): the commands and the expected device output come from documentation and scripted simulators and have not been verified on a real device.
They stay experimental until they are tested and their device output is captured in a lab built with CloudLabBox UNL and checked with the sample application. A later minor release then ends the status.
The default verbs leave them out. Add them with `AddHuaweiDrivers` (templates: `AddHuaweiTemplates`), which raise
`GBNP0001` until you opt in: [experimental drivers](https://saileshbellamkonda.github.io/dotnet-projects/nettiller/07b-platform-notes-and-experimental-drivers.html#74-experimental-drivers).

## Install

```shell
dotnet add package GoldBull.NetTiller.Drivers
```

## Usage

```csharp
builder.Services
    .AddNetTiller("NetTiller")
    .ConfigureDrivers(static drivers => drivers.AddDefaultDrivers())
    .UseSshProtocol("NetTiller:Ssh")
    .UseTextExtractTemplates(static templates => templates.AddDefaultTemplates());   // to parse output
```

| Verb | Effect |
|---|---|
| `AddDefaultDrivers` / `RemoveDefaultDrivers` | The drivers of 10 vendors, all but Huawei; the `generic` driver always stays |
| `AddLinuxDrivers` / `RemoveLinuxDrivers` | The Linux, FRRouting and VyOS drivers only |
| `AddDefaultTemplates` / `RemoveDefaultTemplates` | The parsing templates of the vendors that have them, without Huawei (FRRouting and Nokia have none) |

Drivers do not add templates: call `AddDefaultTemplates` if you parse output.

## You also need

- A protocol: `GoldBull.NetTiller.Protocol.Ssh`, and `GoldBull.NetTiller.Protocol.Telnet` for Telnet devices.
- To parse output: `GoldBull.NetTiller.Templates.TextExtract`.

## Documentation

[Driver catalogue (including how far each platform is verified)](https://saileshbellamkonda.github.io/dotnet-projects/nettiller/07a-driver-catalogue.html)
