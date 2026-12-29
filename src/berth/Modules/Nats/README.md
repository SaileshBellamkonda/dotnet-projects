# GoldBull.Berth.Modules.Nats

A throwaway NATS server container for tests. The package is built on `GoldBull.Berth` and is based on a modified copy of
the Nats module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
NatsContainer nats = new NatsBuilder("nats:2.9.25@sha256:00e8be056a52303b8462161e443d5dca02115cbbed7562da42943857a33bf385").Build();

await nats.StartAsync(cancellationToken);

string connectionString = nats.GetConnectionString();
```

The server has JetStream on and asks for no credentials unless you call `WithUsername` and `WithPassword`; both are
needed then, and the connection string carries them, so do not write it to logs. The server logs with `--debug` and
`--trace`, which includes message contents. Use the container for tests only. The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

**Licence:** the image is not covered by the licence of this package. The NATS server and its official image are published
under the Apache License, Version 2.0.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
