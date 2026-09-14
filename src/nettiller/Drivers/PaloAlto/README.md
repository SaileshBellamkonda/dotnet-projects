# GoldBull.NetTiller.Drivers.PaloAlto

NetTiller driver for Palo Alto Networks PAN-OS.

The driver is checked against output recorded from a PAN-OS 12.1.4 virtual firewall and replayed; it has not been run against a device.

## Install

```shell
dotnet add package GoldBull.NetTiller.Drivers.PaloAlto
```

## Usage

The default verbs of the umbrella package `GoldBull.NetTiller.Drivers` add this driver and its templates too.

```csharp
builder.Services
    .AddNetTiller("NetTiller")
    .ConfigureDrivers(static drivers => drivers.AddPaloAltoDriver())
    .UseSshProtocol("NetTiller:Ssh")
    .UseTextExtractTemplates(static templates => templates.AddPaloAltoTemplates());   // to parse output
```

Device type: `paloalto_panos`. `RemovePaloAltoDriver` takes the driver out again.

## Platform notes

- PAN-OS has a shared candidate configuration. Pass `ConfigOptions.CommitAfter`: `SendConfigAsync` with default
  options is refused without it, so that lines are not left pending for a later commit by someone else.
- There is no save: a commit makes the configuration permanent.
- A firewall that is still starting can accept the login and then end the session without a prompt. The open fails
  with a retriable `DeviceConnectionException`; try again later. No command is sent to ask whether it is ready.

The parsing templates are converted from a community template collection; the package includes the
third-party notice.

## You also need

- `GoldBull.NetTiller.Core` and `GoldBull.NetTiller.Profiles` (installed as dependencies).
- A protocol: `GoldBull.NetTiller.Protocol.Ssh` (or `GoldBull.NetTiller.Protocol.Telnet`).
- To parse output: `GoldBull.NetTiller.Templates.TextExtract`.

## Documentation

[Driver catalogue (including how far each platform is verified)](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/nettiller/07-driver-catalogue.md)
