# GoldBull.NetTiller.Drivers.Fortinet

NetTiller driver for Fortinet FortiOS: connect, run commands, read the configuration, send changes and parse output.

## Install

```shell
dotnet add package GoldBull.NetTiller.Drivers.Fortinet
```

## Usage

```csharp
builder.Services
    .AddNetTiller("NetTiller")
    .ConfigureDrivers(static drivers => drivers.AddFortinetDriver())
    .UseSshProtocol("NetTiller:Ssh")
    .UseTextExtractTemplates(static templates => templates.AddFortinetTemplates());   // to parse output
```

Device type: `fortinet`. `RemoveFortinetDriver` takes the driver out again.

## Platform notes

- There is no configuration mode, commit or save: the lines of a configuration send are written as commands, so
  include the `config` and `end` lines yourself.
- The configuration is read with `show full-configuration`.
- To disable paging, the driver sets the console output mode to `standard`, and restores `more` when the session
  closes. The account needs a role that may change the console settings.
- With virtual domains, `get system interface physical` and `diagnose hardware deviceinfo nic` are typed inside
  `config global`, which the driver leaves with `end`.
- FortiOS 6, 7 and 8 open; any other release is refused before anything is changed.
- The session answers no question of the device (the administrator password, `(y/n)`): it interrupts it and fails the
  command.
- SSH only.

The parsing templates are converted from a community template collection; the package includes the
third-party notice.

## You also need

- `GoldBull.NetTiller.Core` and `GoldBull.NetTiller.Profiles` (installed as dependencies).
- A protocol: `GoldBull.NetTiller.Protocol.Ssh`.
- To parse output: `GoldBull.NetTiller.Templates.TextExtract`.

## Documentation

[Driver catalogue (including how far each platform is verified)](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/nettiller/07-driver-catalogue.md)
