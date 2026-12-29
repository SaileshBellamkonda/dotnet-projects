# GoldBull.Berth.Modules.CockroachDb

A throwaway CockroachDB database container for tests. The package is built on `GoldBull.Berth` and is based on a modified
copy of the CockroachDB module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

**Licence:** the `cockroachdb/cockroach` images are under the licence terms of Cockroach Labs, which differ between
versions and release dates and are not all open source. The module sets no option that accepts them: read the terms of
your image before you use it.

Releases from 18 November 2024, patch releases of older versions such as `v23.1.30` included, are under the CockroachDB
Software License, the file `/licenses/LICENSE` in the image. Using one accepts it. Without a license key it allows only
design, prototyping, testing and development in internal, non-production environments, on a single node, which is what
the module starts, or during an introductory period. The module does not turn off the usage data that the server sends
to Cockroach Labs.

```csharp
CockroachDbContainer cockroachDb = new CockroachDbBuilder("cockroachdb/cockroach:v23.1.30@sha256:498fd3fe0624f317551a16c9a0ac14c274b9ece1a174ae345f2d6cd81f4059df").Build();

await cockroachDb.StartAsync(cancellationToken);

string connectionString = cockroachDb.GetConnectionString();
```

The server runs as a single node without authentication (`--insecure`), so use it for tests only. The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
