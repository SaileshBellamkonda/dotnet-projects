# GoldBull.NetTiller.Drivers.Arista

NetTiller driver for Arista EOS: connect, run commands, read and change configuration, and parse command output.

## Install

```shell
dotnet add package GoldBull.NetTiller.Drivers.Arista
```

## Usage

```csharp
builder.Services
    .AddNetTiller("NetTiller")
    .ConfigureDrivers(static drivers => drivers.AddAristaDriver())
    .UseSshProtocol("NetTiller:Ssh")
    .UseTextExtractTemplates(static templates => templates.AddAristaTemplates());   // to parse output
```

Device type: `arista_eos`. `RemoveAristaDriver` takes the driver out again.

## Platform notes

- Configuration mode is `configure terminal`; `ConfigOptions.SaveAfter` saves to the startup configuration.
- A plain configuration send applies at once. If you enter a configuration session with
  `ConfigOptions.ConfigModeCommand = "configure session <name>"`, send `commit` or `abort` as the last line;
  otherwise the session stays pending.
- `ConfigOptions.CommitAfter` is not supported on this platform.

The parsing templates are converted from a community template collection; the package includes the
third-party notice.

## You also need

- `GoldBull.NetTiller.Core` and `GoldBull.NetTiller.Profiles` (installed as dependencies).
- A protocol: `GoldBull.NetTiller.Protocol.Ssh` (or `GoldBull.NetTiller.Protocol.Telnet`).
- To parse output: `GoldBull.NetTiller.Templates.TextExtract`.

## Documentation

[Driver catalogue (including how far each platform is verified)](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/nettiller/07-driver-catalogue.md)
