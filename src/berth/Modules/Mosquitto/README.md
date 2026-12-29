# GoldBull.Berth.Modules.Mosquitto

A throwaway Eclipse Mosquitto container for tests. The package is built on `GoldBull.Berth` and is based on a modified
copy of the Mosquitto module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
MosquittoContainer mosquitto = new MosquittoBuilder("eclipse-mosquitto:2.0.22").Build();

await mosquitto.StartAsync(cancellationToken);

string connectionString = mosquitto.GetConnectionString();
```

The broker lets anyone connect, over MQTT and over WebSockets. `WithCertificate` adds the two encrypted listeners; they
ask for no credentials either. Use the container for tests only. The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

**Licence:** the image is not covered by the licence of this package. Eclipse Mosquitto is published under the
Eclipse Public License 2.0 or the Eclipse Distribution License 1.0; the image also holds an Alpine Linux system whose
packages have their own licences, some of them the GNU General Public License.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
