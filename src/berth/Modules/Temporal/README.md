# GoldBull.Berth.Modules.Temporal

A throwaway Temporal development server container for tests. The package is built on `GoldBull.Berth` and is based on a
modified copy of the Temporal module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
TemporalContainer temporal = new TemporalBuilder("temporalio/temporal:1.5.1@sha256:597a5dbbcc6e7716b326dde4a51622d5ea0879eb0cf06ff8a94381361d0a987d").Build();

await temporal.StartAsync(cancellationToken);

string grpcAddress = temporal.GetGrpcAddress();
```

The container runs `temporal server start-dev`, the development server of the Temporal CLI, without TLS or
authentication. `GetWebUiAddress` returns the address of the web interface. Use the container for tests only. The
package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

**Licence:** the image is not covered by the licence of this package. The Temporal CLI and Temporal server are published
under the MIT License; the image also holds an Alpine Linux system whose packages have their own licences, some of them
the GNU General Public License.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
