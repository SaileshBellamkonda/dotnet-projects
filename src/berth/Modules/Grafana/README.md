# GoldBull.Berth.Modules.Grafana

A throwaway Grafana container for tests. The package is built on `GoldBull.Berth` and is based on a modified copy of the
Grafana module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
GrafanaContainer grafana = new GrafanaBuilder("grafana/grafana:12.2.7").Build();

await grafana.StartAsync(cancellationToken);

string baseAddress = grafana.GetBaseAddress();
```

The administrator is `admin` with the password `admin` unless you call `WithUsername` and `WithPassword`.
`WithAnonymousAccessEnabled` lets everyone in as an administrator, without signing in. Use the container for tests only.
A container engine with the `docker` command line has to be installed.

**Licence:** the image is not covered by the licence of this package. Grafana is published under the
[GNU Affero General Public License version 3](https://github.com/grafana/grafana/blob/main/LICENSE), a copyleft licence
with obligations for people who change Grafana and let others use it over a network. Read it before you use the image
for more than running it in tests.
