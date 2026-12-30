# GoldBull.Berth.Modules.Db2

A throwaway IBM Db2 container for tests. The package is built on `GoldBull.Berth` and is based on a modified copy of the
Db2 module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
Db2Container db2 = new Db2Builder("icr.io/db2_community/db2:12.1.0.0@sha256:feaf79431bedf185b1fc8fcf2ac2ae020be54eb78e774d44bf467da55e63e1e2")
    .WithAcceptLicenseAgreement(true)
    .Build();

await db2.StartAsync(cancellationToken);

string connectionString = db2.GetConnectionString();
```

The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

## License of the server

The package contains no IBM software. **Downloading, copying or using the Db2 image accepts IBM's agreement**, the
International License Agreement for Non-Warranted Programs in `/licenses/LA_en` of the image: it says so for
downloading as well as for use, so pulling the image already falls under it. Read the agreement before you pull. The
container starts only with `LICENSE=accept`; the module never sets that by itself, and `Build` fails unless you call
`WithAcceptLicenseAgreement(true)`. Among the terms of the agreement and of the license information in
`/licenses/LI_en`, as read in `db2:12.1.0.0`:

- the image applies a Db2 Community Edition license; the license information in the image, written for version 11.5.7,
  allows at most 4 processor cores and 16 GB of memory on each physical or virtual server, and excludes SQL Replication
  with other databases, Q Replication, Change Data Capture (with one exception) and some federated access. IBM's terms
  for version 12.1 may be stricter;
- on 30 days' notice you give IBM a yearly report of your deployments;
- IBM and its auditors may verify your compliance;
- IBM collects business contact and account usage information, also with tracking technologies during use.

For this reason this repository builds the tests of this module and does not run the ones that start the image.

## Privileged mode

**The container runs privileged.** Whatever runs in it can get the control of the machine that runs the engine. A
runtime that does not allow this cannot run the module.

## Client

The IBM .NET driver is a separate package under IBM's own terms. On Linux its `clidriver/lib` directory has to be on
`LD_LIBRARY_PATH`. The tests of this repository leave that native client out of their build output.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
