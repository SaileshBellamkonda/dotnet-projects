# GoldBull.Berth.Modules.ActiveMq

A throwaway Apache ActiveMQ Artemis container for tests. The package is built on `GoldBull.Berth` and is based on a
modified copy of the ActiveMq module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
ArtemisContainer artemis = new ArtemisBuilder("apache/artemis:2.58.0@sha256:6ab6342e05768a6b174b5c55fd0bf89276e69709f217f52cb5b5344e25d1aa6f").Build();

await artemis.StartAsync(cancellationToken);

string brokerAddress = artemis.GetBrokerAddress();
```

The user is `artemis` with the password `artemis` unless you call `WithUsername` and `WithPassword`. The broker address
carries both, so do not write it to logs. Use the container for tests only. The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

**Licence:** the image is not covered by the licence of this package. Apache ActiveMQ Artemis is published under the
Apache License, Version 2.0; the image also holds an operating system and a Java runtime under their own licences.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
