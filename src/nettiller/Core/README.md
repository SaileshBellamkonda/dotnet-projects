# GoldBull.NetTiller.Core

Drive network devices through their command line from .NET: run show commands, push configuration, take configuration
snapshots and compare them, and run an operation across a fleet. `INetTillerClient` handles the connection, prompts,
paging and the enable and configuration modes, so your code deals with commands and results.

## Install

```shell
dotnet add package GoldBull.NetTiller.Core
```

## Usage

```csharp
builder.Services
    .AddNetTiller("NetTiller", validateOptionsOnStart: true)               // credentials and timeouts from configuration
    .ConfigureDrivers(static drivers => drivers.AddCiscoIosDriver())     // GoldBull.NetTiller.Drivers.Cisco
    .UseSshProtocol("NetTiller:Ssh", validateOptionsOnStart: true);       // GoldBull.NetTiller.Protocol.Ssh
```

```csharp
public sealed class VersionReader(INetTillerClient client)
{
    public async Task<string> ReadAsync(string host, CancellationToken cancellationToken)
    {
        DeviceTarget target = new(host, DeviceType: "cisco_ios");
        CommandResult result = await client.SendCommandAsync(target, "show version", cancellationToken: cancellationToken);

        return result.Output;
    }
}
```

`INetTillerClient` also has `SendCommandsAsync`, `SendConfigAsync`, `GetConfigAsync`, `TestConnectionAsync`,
`TransferFileAsync`, `DetectDeviceTypeAsync` and `ExecuteAsync` (several steps on one session). `ConfigDiff.Compare`
compares two configuration texts.

The package adds its namespaces as global usings, so no `using` lines are needed for NetTiller types.

## You also need

This package contains no wire protocol, and only the `generic` driver.

- A protocol: `GoldBull.NetTiller.Protocol.Ssh` or `GoldBull.NetTiller.Protocol.Telnet`. Without one, a call fails with
  `DeviceUnsupportedException`.
- Drivers: `GoldBull.NetTiller.Drivers.<Vendor>`, or `GoldBull.NetTiller.Drivers` for all vendors.
- To parse command output: `GoldBull.NetTiller.Templates.TextExtract`.

## Documentation

[Standalone use guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/nettiller/01-standalone-use.md)
