# GoldBull.Berth.Modules.Toxiproxy

A throwaway Toxiproxy container for tests, to add latency and other faults to network connections. The package is built
on `GoldBull.Berth` and is based on a modified copy of the Toxiproxy module of
[Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
ToxiproxyContainer toxiproxy = new ToxiproxyBuilder("ghcr.io/shopify/toxiproxy:2.12.0@sha256:9378ed52a28bc50edc1350f936f518f31fa95f0d15917d6eb40b8e376d1a214e")
    .WithNetwork(network)
    .Build();

await toxiproxy.StartAsync(cancellationToken);

ushort controlPort = toxiproxy.GetMappedPublicPort(ToxiproxyBuilder.TOXIPROXY_CONTROL_PORT);
ushort proxyPort = toxiproxy.GetMappedPublicPort(ToxiproxyBuilder.FIRST_PROXIED_PORT);
```

Configure proxies and faults through the HTTP API on the control port, for example with a Toxiproxy client package. The
container publishes 32 ports for proxies, from `FirstProxiedPort` on; a proxy listens on one of them and forwards to
another container of the same network. The API has no authentication, so use the container for tests only. The package
needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

**Licence:** the image is not covered by the licence of this package. Toxiproxy is published by Shopify under the MIT
License.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
