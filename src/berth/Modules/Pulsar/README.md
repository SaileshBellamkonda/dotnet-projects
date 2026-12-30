# GoldBull.Berth.Modules.Pulsar

A throwaway Apache Pulsar container for tests. The package is built on `GoldBull.Berth` and is based on a modified copy of
the Pulsar module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
PulsarContainer pulsar = new PulsarBuilder("apachepulsar/pulsar:4.0.2@sha256:8c0729055f56a8e30dec5d3cc7f85bd1aea9485858e95da57b96b9e43833b910").Build();

await pulsar.StartAsync(cancellationToken);

string brokerAddress = pulsar.GetBrokerAddress();
```

The broker runs in standalone mode and accepts clients without authentication unless you call `WithAuthentication`; then
`CreateAuthenticationTokenAsync` returns a token. `WithFunctionsWorker` turns the functions worker on. Use the container
for tests only. The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

**Licence:** the image is not covered by the licence of this package. Apache Pulsar is published under the Apache License,
Version 2.0; the image also holds third-party libraries, an operating system and a Java runtime under their own licences.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
