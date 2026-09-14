# GoldBull.NetTiller.Drivers.MikroTik

NetTiller driver for MikroTik RouterOS 7.

## Install

```shell
dotnet add package GoldBull.NetTiller.Drivers.MikroTik
```

## Usage

```csharp
builder.Services
    .AddNetTiller("NetTiller")
    .ConfigureDrivers(static drivers => drivers.AddMikroTikDriver())
    .UseSshProtocol("NetTiller:Ssh")
    .UseTextExtractTemplates(static templates => templates.AddMikroTikTemplates());   // to parse output
```

Device type: `mikrotik_routeros`. `RemoveMikroTikDriver` takes the driver out again.

## Platform notes

- RouterOS has no configuration mode, commit or save: lines apply at once.
- The configuration is read with `/export`.
- SSH only.
- A router that still asks for a new password at login fails the open with `DeviceAuthenticationException`; nothing is
  typed in answer to the password change.

The parsing templates are converted from a community template collection; the package includes the
third-party notice.

## You also need

- `GoldBull.NetTiller.Core` and `GoldBull.NetTiller.Profiles` (installed as dependencies).
- A protocol: `GoldBull.NetTiller.Protocol.Ssh`.
- To parse output: `GoldBull.NetTiller.Templates.TextExtract`.

## Documentation

[Driver catalogue (including how far each platform is verified)](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/nettiller/07-driver-catalogue.md)
