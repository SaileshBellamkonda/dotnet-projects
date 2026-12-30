# GoldBull.Berth.Modules.Redpanda

A throwaway Redpanda container for tests. The package is built on `GoldBull.Berth` and is based on a modified copy of the
Redpanda module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
RedpandaContainer redpanda = new RedpandaBuilder("docker.redpanda.com/redpandadata/redpanda:v22.2.13@sha256:87ad4244aa5471df5efc20e513b4d829aedba72ceb7d34aa1ced2302364616cb").Build();

await redpanda.StartAsync(cancellationToken);

string bootstrapAddress = redpanda.GetBootstrapAddress();
```

The broker accepts connections without authentication, so use the container for tests only. The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

**Licence:** the image is not covered by the licence of this package. Read its terms before you use it.

- The image `v22.2.13` names the Redpanda Community License as the licence of its package and calls the content
  proprietary. It ships no licence text of its own.
- The [Redpanda Community Edition License](https://www.redpanda.com/legal/redpanda-community-edition-license) says that
  downloading, installing or using the software accepts it. The grant can be revoked, is for internal business use, and
  does not allow offering the software as a streaming or queuing service or licensing Enterprise Features.
- Redpanda's current texts put the Community Edition under the Business Source License 1.1. The image holds no text of
  that licence, so whether it covers this version is not settled here.

The tests of this module run `v22.2.13` only. Another tag can come under other terms, so check them first.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
