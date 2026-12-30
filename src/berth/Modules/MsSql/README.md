# GoldBull.Berth.Modules.MsSql

A throwaway Microsoft SQL Server container for tests. The package is built on `GoldBull.Berth` and is based on a modified
copy of the MsSql module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

**Licence:** the module sets `ACCEPT_EULA=Y` on the container, so it accepts the SQL Server licence terms for you. Read
the terms of the image you use, and use the module only if you accept them. The image runs the Developer edition, whose
license is for design, development and test, not for production.

```csharp
MsSqlContainer msSql = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-CU14-ubuntu-22.04@sha256:c1aa8afe9b06eab64c9774a4802dcd032205d1be785b1fd51e1c0151e7586b74").Build();

await msSql.StartAsync(cancellationToken);

string connectionString = msSql.GetConnectionString();
```

The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html). The
image is large, so the first pull takes a while.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
