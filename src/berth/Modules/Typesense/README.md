# GoldBull.Berth.Modules.Typesense

A throwaway Typesense search server for tests. The package is built on `GoldBull.Berth` and is based on a modified copy
of the Typesense module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

**Licence:** the Typesense server in the `typesense/typesense` images is under the GNU General Public License 3.0. The
module only starts it as a separate program and sets no option that accepts a licence.

```csharp
TypesenseContainer typesense = new TypesenseBuilder("typesense/typesense:28.0").Build();

await typesense.StartAsync(cancellationToken);

string baseAddress = typesense.GetBaseAddress();
```

Send the API key, `TypesenseBuilder.DefaultApiKey` unless `WithApiKey` sets another, in the `X-TYPESENSE-API-KEY`
header. The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
