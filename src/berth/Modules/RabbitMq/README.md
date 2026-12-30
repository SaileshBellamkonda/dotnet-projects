# GoldBull.Berth.Modules.RabbitMq

A throwaway RabbitMQ container for tests. The package is built on `GoldBull.Berth` and is based on a modified copy of the
RabbitMq module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
RabbitMqContainer rabbitMq = new RabbitMqBuilder("rabbitmq:3.11.28@sha256:d3a929ba16d0da7f3e495949139f73ee1c79ad4f87821ce8b43514f2c376d4fd").Build();

await rabbitMq.StartAsync(cancellationToken);

string connectionString = rabbitMq.GetConnectionString();
```

The user is `rabbitmq` with the password `rabbitmq` unless you call `WithUsername` and `WithPassword`. The connection
string carries both, so do not write it to logs. Use the container for tests only. The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

**Licence:** the image is not covered by the licence of this package. RabbitMQ server is published under the
Mozilla Public License, version 2.0; the image also holds Erlang, OpenSSL and an operating system under their own
licences.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
