# GoldBull.Berth.Modules.Oracle

A throwaway Oracle Database container for tests. The package is built on `GoldBull.Berth` and is based on a modified copy
of the Oracle module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

**Licence:** the images that the module is made for, `gvenzl/oracle-xe` and `gvenzl/oracle-free`, contain Oracle
Database. Using one is using that database under Oracle's licence terms for its edition. The module sets no option that
accepts them: read the terms of the image before you use it, and use it only if you accept them.

```csharp
OracleContainer oracle = new OracleBuilder("gvenzl/oracle-xe:21.3.0-slim-faststart").Build();

await oracle.StartAsync(cancellationToken);

string connectionString = oracle.GetConnectionString();
```

The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html). The
images are large, so the first pull takes a while.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
