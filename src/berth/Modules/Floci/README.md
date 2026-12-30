# GoldBull.Berth.Modules.Floci

A throwaway Floci container, a local emulator of AWS services, for tests. The package is built on `GoldBull.Berth` and
is based on a modified copy of the Floci module of
[Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
FlociContainer floci = new FlociBuilder("floci/floci:1.5.13@sha256:9cce05d44860a0074bffc8eaddafd4f468da66428f3e9fcb2db5d61266a3b9d4").Build();

await floci.StartAsync(cancellationToken);

string serviceUrl = floci.GetConnectionString();
```

`GetConnectionString` returns the service URL for the AWS SDK. `FlociBuilder.ACCESS_KEY`, `FlociBuilder.SECRET_KEY` and
`FlociBuilder.REGION` hold values for a client. The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

**Licence:** the image is not covered by the licence of this package. The Floci source of version 1.5.13 is published
under the MIT License; the image is built on a Red Hat Universal Base Image and holds further software under its own
licences.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
