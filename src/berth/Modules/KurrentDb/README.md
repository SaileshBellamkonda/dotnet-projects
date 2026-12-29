# GoldBull.Berth.Modules.KurrentDb

A throwaway KurrentDB container for tests. The package is built on `GoldBull.Berth` and is based on a modified copy of
the KurrentDb module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
KurrentDbContainer kurrentDb = new KurrentDbBuilder("kurrentplatform/kurrentdb:25.1.4@sha256:455ce2af7120d8fc72ea2d51a80321d12334e7ed409a7d0357f05f32a9f91f41").Build();

await kurrentDb.StartAsync(cancellationToken);

string connectionString = kurrentDb.GetConnectionString();
```

The server runs as one node with all projections and without TLS or authentication, so use the container for tests only.
The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

**Licence:** the image is not covered by the licence of this package, and its licence is not an open source licence. The
image `25.1.4` is under the Kurrent License v1, which it holds in `/opt/kurrentdb/LICENSE.md`:

- using the software accepts the terms;
- you may not provide it to third parties as a hosted or managed service that gives access to a substantial set of its
  features;
- you may not change, disable or circumvent its licence key mechanisms, or remove its licence and copyright notices;
- whoever gets a copy of the software from you must get the terms too.

The module sets no licence key. Kurrent's documentation lists enterprise features that need one, among them database
statistics, ad-hoc SQL queries, OTLP export, some connectors, stream policies, encryption at rest and LDAPS or OAuth
authentication. Read the terms of the version you use.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
