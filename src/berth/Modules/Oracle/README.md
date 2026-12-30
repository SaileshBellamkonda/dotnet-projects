# GoldBull.Berth.Modules.Oracle

A throwaway Oracle Database container for tests. The package is built on `GoldBull.Berth` and is based on a modified copy
of the Oracle module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

**Licence:** the images that the module is made for, Oracle's own `database/free` and `database/express` on
`container-registry.oracle.com`, contain Oracle Database under the Oracle Free Use Terms and Conditions, the file
`/usr/share/doc/oracle-free-26ai/LICENSE` in the Free image. They allow internal use of the **unmodified** programs, to
develop, test, prototype and demonstrate your applications and to run your own business operations. The module sets no
option that accepts them: read the terms before you use an image, and use it only if you accept them. Oracle Database
Free uses at most 2 CPUs and 2 GB of memory, holds at most 12 GB of user data and gets no patches or support.

```csharp
OracleContainer oracle = new OracleBuilder("container-registry.oracle.com/database/free:23.26.4.0-lite-amd64@sha256:51836f712638fff7fd6d9cf8fe2d8cc91b3bd910aaad30292eb9c58935cbce5f").Build();

await oracle.StartAsync(cancellationToken);

string connectionString = oracle.GetConnectionString();
```

Oracle's images create no application user, so the module creates the configured one. A startup callback of your own
replaces that step; connect as `system` then. `WithDatabase` can name only a database that the image holds or creates:
Oracle's Free image holds `FREEPDB1`. The `gvenzl/oracle-xe` and `gvenzl/oracle-free` images work too.

The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html). The
images are large, so the first pull takes a while.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
