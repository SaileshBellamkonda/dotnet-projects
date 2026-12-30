# GoldBull.Berth.Modules.Consul

A throwaway HashiCorp Consul container for tests. The package is built on `GoldBull.Berth` and is based on a modified
copy of the Consul module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
ConsulContainer consul = new ConsulBuilder("consul:1.15.4@sha256:10084bbbed746968b0b9f8edab2f8552e44f117e35b88153a5e0a3ad1e15aa1a").Build();

await consul.StartAsync(cancellationToken);

string address = consul.GetBaseAddress();
```

The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html). The
container asks for the capability `IPC_LOCK`, with which its processes can lock memory of the machine that runs the
engine.

## License of the server

The package contains no Consul software, and the license of the server depends on its version. Consul 1.15.4 is
licensed under the Mozilla Public License, version 2.0. From version 1.17 the publisher's license is the Business
Source License 1.1, which limits production use; read the terms of a later image before you name it. The image you
name also holds the software of its base system, under licenses of their own.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
