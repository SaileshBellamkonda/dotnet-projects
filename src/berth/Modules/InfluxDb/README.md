# GoldBull.Berth.Modules.InfluxDb

A throwaway InfluxDB 2 database for tests. The package is built on `GoldBull.Berth` and is based on a modified copy of the
InfluxDB module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
InfluxDbContainer influxDb = new InfluxDbBuilder("influxdb:2.7.12@sha256:3de4b6d4a18415d3d0e3b1c6409be46630bf6e5a01fcab3000b00c5c809128df").WithAdminToken("test-token").Build();

await influxDb.StartAsync(cancellationToken);

string address = influxDb.GetAddress();
```

The server is set up with the user, password, organization and bucket of the `InfluxDbBuilder.DEFAULT_*` constants until
the builder sets others. The module is made for InfluxDB 2 images. The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
