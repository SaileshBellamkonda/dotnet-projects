# GoldBull.Berth.Modules.Neo4j

A throwaway Neo4j container for tests. The package is built on `GoldBull.Berth` and is based on a modified copy of the
Neo4j module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
Neo4jContainer neo4j = new Neo4jBuilder("neo4j:5.4.0@sha256:e625de2c59795afe0d58c81aed32a3771858e069c537123fb55ae958246cd66b").Build();

await neo4j.StartAsync(cancellationToken);

string connectionString = neo4j.GetConnectionString();
```

The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

## License of the server

The package contains no Neo4j software. The Community Edition image, such as `neo4j:5.4.0`, holds software under the GNU
General Public License, version 3, and asks for no acceptance; see `/var/lib/neo4j/LICENSE.txt` and `NOTICE.txt` in the
image. The image also holds a Java runtime and the software of its base system, under licenses of their own.

## Enterprise Edition

`WithEnterpriseEdition(true)` selects the `-enterprise` image and accepts its publisher's license agreement by setting
`NEO4J_ACCEPT_LICENSE_AGREEMENT=yes`. The module never does so unless you pass `true`, and it refuses to build an
Enterprise container that has not accepted. By the words of the image, you must accept the agreement to use the
Enterprise Edition, and use without a commercial license or an evaluation license of the publisher is prohibited. Read
the terms at https://neo4j.com/terms/licensing/ before you pass `true`. This repository builds Enterprise containers in
memory to test the builder, and never starts or tests the Enterprise image.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
