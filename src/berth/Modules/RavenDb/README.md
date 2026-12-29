# GoldBull.Berth.Modules.RavenDb

A throwaway RavenDB container for tests. The package is built on `GoldBull.Berth` and is based on a modified copy of
the RavenDb module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
RavenDbContainer ravenDb = new RavenDbBuilder("ravendb/ravendb:5.4-ubuntu-latest@sha256:169bd94471f0692a1cc6c6c1cc0062fa109d9c5051d7c8e858da709ba9d44836").Build();

await ravenDb.StartAsync(cancellationToken);

string connectionString = ravenDb.GetConnectionString();
```

The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

## License of the server

The package contains no RavenDB software. **Using the RavenDB image accepts its publisher's agreement**, the End User
License Agreement in the file `/opt/RavenDB/LICENSE.txt` of the image: by its words, installing, copying or otherwise
using the software binds you to it. Read it before you use this module. Among its terms:

- without a product license key, the server is used under the terms of the GNU Affero General Public License,
  version 3; with a purchased key, the terms of the agreement apply instead;
- a right of publicity: the licensee irrevocably permits the publisher to use its business name, logo and trademarks,
  also in marketing;
- the publisher may change the agreement, and further use after a posted change accepts it.

The module needs no key and sets nothing that accepts terms. For this reason this repository builds the tests of this
module and does not run them.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
