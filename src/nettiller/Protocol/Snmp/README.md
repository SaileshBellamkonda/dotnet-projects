# GoldBull.NetTiller.Protocol.Snmp

The SNMP protocol package of NetTiller. It adds SNMP to a credential domain as an endpoint protocol, beside the
session protocol of the domain.

The package has no client yet: it registers the endpoint protocol and nothing more. SNMP operations are planned.

## Install

```shell
dotnet add package GoldBull.NetTiller.Protocol.Snmp
```

## Usage

```csharp
services.AddNetTiller("NetTiller")
    .UseSnmpProtocol();
```

The registered endpoint uses UDP, defaults to port 161 and guards every operation as a connection attempt of its own.
Calling `UseSnmpProtocol` again for the same domain adds nothing.

## Dependencies

The package references `GoldBull.NetTiller.Core` and declares no package of its own.

## Documentation

[NetTiller guide](https://saileshbellamkonda.github.io/dotnet-projects/nettiller/index.html)
