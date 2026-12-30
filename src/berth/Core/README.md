# GoldBull.Berth

Throwaway containers for tests, described with a fluent builder API. The package is based on a modified copy of
[Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

The builders are in `GoldBull.Berth.Builders`, and a container, network, volume or image starts from them:

```csharp
IContainer container = new ContainerBuilder("nginx:1.29@sha256:1881968aff6f7cdcc4b888c00a11f4ce241ad7ec957e0cb4a9e19e93a3ff87ea")
	.WithPortBinding(80, true)
	.Build();

await container.StartAsync(cancellationToken);
```

The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

## Networks across engines

On a Windows machine, `wslc`, `wsl` and Windows containers that share a network reach each other by name and port over
TCP, when the target port is published. The package forwards the connections through stand-in containers. A `wsl`
container reaches a `wslc` service through an SSH tunnel that the test process opens to the stand-in.

A `wslc` container reaches a Windows or `wsl` service through the host loopback name of `wslc` (`host.wslc.internal`, or the one
that `session.hostLoopback` sets), which needs WSL 3.0.5 or later and must not be turned off.

When a Windows container needs a Linux service, the package adds one inbound firewall rule limited to the NAT subnet.
Without elevation it fails with an error that holds the command to add the rule.

The Windows stand-in runs on `mcr.microsoft.com/windows/servercore`, under the
[Supplemental License for Windows Container Base Images](https://learn.microsoft.com/virtualization/windowscontainers/images-eula).
By using the image you accept its terms:

- It may only be used with a validly licensed host of the corresponding version and edition: Windows Server Standard or
  Datacenter, Windows 10 client or Windows 10 IoT.
- On a client host, any number of containers may run for test or development purposes only; production use is not
  allowed.

Installation, runtimes, limits and compose: [the Berth guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/index.html).
