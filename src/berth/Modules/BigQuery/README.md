# GoldBull.Berth.Modules.BigQuery

A throwaway BigQuery emulator in a container for tests. The package is built on `GoldBull.Berth` and is based on a
modified copy of the BigQuery module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
BigQueryContainer bigQuery = new BigQueryBuilder("ghcr.io/goccy/bigquery-emulator:0.4.4").Build();

await bigQuery.StartAsync(cancellationToken);

string endpoint = bigQuery.GetEmulatorEndpoint();
```

The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

## License of the emulator

The package contains no software of the emulator. The image is
[bigquery-emulator](https://github.com/goccy/bigquery-emulator), a community project under the MIT License; it is not a
product of Google. The image holds Debian packages under their own licenses.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
