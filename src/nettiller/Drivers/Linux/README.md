# GoldBull.NetTiller.Drivers.Linux

NetTiller driver for a Linux host: the shell is treated as the device command line.

## Install

```shell
dotnet add package GoldBull.NetTiller.Drivers.Linux
```

## Usage

```csharp
builder.Services
    .AddNetTiller("NetTiller")
    .ConfigureDrivers(static drivers => drivers.AddLinuxDriver())
    .UseSshProtocol("NetTiller:Ssh")
    .UseTextExtractTemplates(static templates => templates.AddLinuxTemplates());   // to parse output
```

Device type: `linux`. `RemoveLinuxDriver` takes the driver out again.

## Platform notes

- With an enable secret (`PrivilegedModeSecret`, the sudo password), the session runs as root through `sudo -s`. A
  refused password is not typed again: the session leaves the question with Ctrl-C and the elevation fails.
- Linux has no single configuration. To use `GetConfigAsync`, name the command that prints yours:

  ```csharp
  drivers.AddLinuxDriver()
      .UpdateLinuxDriver(static options => options.RunningConfigCommand = "cat /etc/network/interfaces");
  ```

- The driver brings the command set for SCP file transfer.
- SSH only.

The parsing templates are converted from a community template collection; the package includes the
third-party notice.

## You also need

- `GoldBull.NetTiller.Core` and `GoldBull.NetTiller.Profiles` (installed as dependencies).
- A protocol: `GoldBull.NetTiller.Protocol.Ssh`.
- To parse output: `GoldBull.NetTiller.Templates.TextExtract`.

## Documentation

[Driver catalogue (including how far each platform is verified)](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/nettiller/07-driver-catalogue.md)
