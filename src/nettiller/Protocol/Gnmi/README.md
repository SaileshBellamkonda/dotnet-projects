# GoldBull.NetTiller.Protocol.Gnmi

The gNMI protocol package of NetTiller. It adds gNMI to a credential domain as an endpoint protocol, beside the
session protocol of the domain.

The package has no client yet: it registers the endpoint protocol and nothing more. gNMI operations and the gNOI
services are planned.

## Install

```shell
dotnet add package GoldBull.NetTiller.Protocol.Gnmi
```

## Usage

```csharp
services.AddNetTiller("NetTiller")
    .UseGnmiProtocol();
```

The registered endpoint uses TCP, defaults to port 9339 (a common choice, not a standard assignment) and accepts a
password, a token or a client certificate. Calling `UseGnmiProtocol` again for the same domain adds nothing.

## Dependencies

The package references `GoldBull.NetTiller.Core` and three packages:

- `Grpc.Net.Client` (Apache-2.0)
- `Google.Protobuf` (BSD-3-Clause)
- `Grpc.Tools` (Apache-2.0), used at build time only and not a dependency of the package

## Native AOT and trimming

The package makes no AOT claim: `IsAotCompatible` is `false`. The gRPC client stack with code generated from the same
definitions measured clean on linux-x64 and win-x64, and the claim follows once a smoke host has exercised the package.

## Protocol definitions and licence

The package holds internal code generated from unmodified OpenConfig definitions: gNMI v0.14.1, gNOI v0.8.0, Bootz
v0.6.1 and gNSI v1.9.0. The definitions and the code generated from them are licensed under the Apache License 2.0,
not under the licence of the package. The `THIRD-PARTY-NOTICES.OpenConfig.md` file in the package holds the notice.

## Documentation

[NetTiller guide](https://saileshbellamkonda.github.io/dotnet-projects/nettiller/index.html)
