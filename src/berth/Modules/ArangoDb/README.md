# GoldBull.Berth.Modules.ArangoDb

A throwaway ArangoDB container for tests. The package is built on `GoldBull.Berth` and is based on a modified copy of
the ArangoDb module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
ArangoDbContainer arangoDb = new ArangoDbBuilder("arangodb:3.11.5").Build();

await arangoDb.StartAsync(cancellationToken);

string address = arangoDb.GetTransportAddress();
```

The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

## License of the server

The package contains no ArangoDB software, and the license of the image depends on its version. The server of the image
`arangodb:3.11.5` is licensed under the Apache License, Version 2.0; its `LICENSES-OTHER-COMPONENTS.md` names the parts
it includes and their licenses. From version 3.12 the publisher has other terms: the source code is under the Business
Source License 1.1, which limits offering the database to third parties, and the publisher's images carry terms of their
own. Read the terms of a later image before you name it. The image you name also holds the software of its base system,
under licenses of their own.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
