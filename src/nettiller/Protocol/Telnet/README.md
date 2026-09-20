# GoldBull.NetTiller.Protocol.Telnet

The Telnet transport of NetTiller, for devices that cannot be reached over SSH. Telnet sends everything, the password
included, in cleartext. For that reason it stays off until you set `TelnetOptions.Allow`, even after you select it.

## Install

```shell
dotnet add package GoldBull.NetTiller.Protocol.Telnet
```

## Usage

A credential domain has one session protocol. Keep Telnet devices in a domain of their own:

```csharp
builder.Services
    .AddNetTiller("NetTiller:Legacy", serviceKey: "legacy")
    .ConfigureDrivers(static drivers => drivers.AddCiscoIosDriver())
    .UseTelnetProtocol(static telnet => telnet.Allow = true);
```

```csharp
public sealed class LegacyReader([FromKeyedServices("legacy")] INetTillerClient client)
{
    public Task<CommandResult> ReadAsync(string host, CancellationToken cancellationToken) =>
        client.SendCommandAsync(new DeviceTarget(host, DeviceType: "cisco_ios"), "show version",
            cancellationToken: cancellationToken);
}
```

The default port is 23 (`TelnetOptions.DefaultPort` changes it). The driver of the platform has to accept a login
dialog in the session; not every platform does.

## You also need

- `GoldBull.NetTiller.Core` (installed as a dependency).
- A driver package for your devices.

## Documentation

[Options guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/nettiller/03-options.md)
