# GoldBull.Berth.Modules.ArangoDb

A throwaway ArangoDB container for tests. The package is built on `GoldBull.Berth` and is based on a modified copy of
the ArangoDb module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
ArangoDbContainer arangoDb = new ArangoDbBuilder("arangodb:3.12.15@sha256:057850a585157fb7d70817a39ee42242155780379573e5d8638d1f2ce593b38e").Build();

await arangoDb.StartAsync(cancellationToken);

string address = arangoDb.GetTransportAddress();
```

The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

## License of the server

The package contains no ArangoDB software. From version 3.12 the publisher's terms for its images do not agree with each
other, so decide which apply to you before you use one:

- The image `arangodb:3.12.15` holds an Evaluation License Agreement, `/usr/share/doc/arangodb3/LICENSE.txt.gz`. It
  allows internal evaluation only, and excludes development, quality assurance and testing of other software.
- The publisher's Docker Hub page names the ArangoDB Community License: internal business purposes, with less than
  100 GB of data.
- The publisher's download page names developer terms: internal development, testing and evaluation, and no production
  or commercial use.

Images up to 3.11 are under the Apache License, Version 2.0; 3.11 is out of support since 30 May 2025. The image also
holds the software of its base system, under licenses of their own.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
