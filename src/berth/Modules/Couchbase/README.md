# GoldBull.Berth.Modules.Couchbase

A throwaway Couchbase Server container for tests. The package is built on `GoldBull.Berth` and is based on a modified
copy of the Couchbase module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
CouchbaseContainer couchbase = new CouchbaseBuilder("couchbase:community-7.0.2@sha256:19698d38ea39a37df127b8aedc8a0a636e6b70d05dac2ff8ae8bd7eb23367bfe").Build();

await couchbase.StartAsync(cancellationToken);

string connectionString = couchbase.GetConnectionString();
```

The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

## License of the server

The package contains no Couchbase software. **Running the Couchbase Server image accepts its publisher's agreement**;
for the Community Edition that is the Couchbase Community Edition License Agreement, the file
`/opt/couchbase/LICENSE.txt` in the image. Read it before you use this module. Among its terms:

- the license is for your internal business purposes and to develop products that interact with the software;
- clusters of at most five nodes;
- no offering the software on a standalone basis;
- Couchbase may verify your use, also with data the software sends it, and charges for use in breach.

The Enterprise Edition images have terms of their own. For this reason this repository builds the tests of this module
and does not run them.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
