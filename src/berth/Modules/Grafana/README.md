# GoldBull.Berth.Modules.Grafana

A throwaway Grafana container for tests. The package is built on `GoldBull.Berth` and is based on a modified copy of the
Grafana module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
GrafanaContainer grafana = new GrafanaBuilder("grafana/grafana:12.2.7@sha256:02193eaeb4a805593f0a2111e9385fc59d7b8cf76e69cfc3145e12ca944b8b17").Build();

await grafana.StartAsync(cancellationToken);

string baseAddress = grafana.GetBaseAddress();
```

The administrator is `admin` with the password `admin` unless you call `WithUsername` and `WithPassword`.
`WithAnonymousAccessEnabled` lets everyone in as an administrator, without signing in. Use the container for tests only.
The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

**Licence:** the image is not covered by the licence of this package. Grafana is published under the
[GNU Affero General Public License version 3](https://github.com/grafana/grafana/blob/main/LICENSE), a copyleft licence
with obligations for people who change Grafana and let others use it over a network. Read it before you use the image
for more than running it in tests.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
