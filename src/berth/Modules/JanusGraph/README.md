# GoldBull.Berth.Modules.JanusGraph

A throwaway JanusGraph container for tests. The package is built on `GoldBull.Berth` and is based on a modified copy of
the JanusGraph module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
JanusGraphContainer janusGraph = new JanusGraphBuilder("janusgraph/janusgraph:1.0.0@sha256:164893be6d2bb20d07729413fbae7e844d26ddbb2ebdad4cd3bad9187f464faa").Build();

await janusGraph.StartAsync(cancellationToken);

int port = janusGraph.GetMappedPublicPort(JanusGraphBuilder.JANUS_GRAPH_PORT);
```

The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

## License of the server

The package contains no JanusGraph software. JanusGraph is licensed under the Apache License, Version 2.0, and its
documentation under CC BY 4.0; see `/opt/janusgraph/LICENSE.txt` and `NOTICE.txt` in the image, which also name the
parts it includes, among them Oracle Berkeley DB Java Edition under the Apache License, Version 2.0. The image you name
also holds a Java runtime and the software of its base system, under licenses of their own.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
