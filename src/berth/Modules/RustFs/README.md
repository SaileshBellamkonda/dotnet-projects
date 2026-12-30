# GoldBull.Berth.Modules.RustFs

A throwaway RustFS container, S3-compatible object storage, for tests. The package is built on `GoldBull.Berth` and
follows the modules of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
RustFsContainer rustFs = new RustFsBuilder("rustfs/rustfs:1.1.0@sha256:2b7ab5b97481d4670de29826b09999ec809ad94e1825cec39642023477742620").Build();

await rustFs.StartAsync(cancellationToken);

string serviceUrl = rustFs.GetConnectionString();
string accessKey = rustFs.AccessKey;
string secretKey = rustFs.SecretKey;
```

`GetConnectionString` returns the service URL for an S3 client, which has to address buckets in the path
(`ForcePathStyle` of the AWS SDK). `WithAccessKey` and `WithSecretKey` change the keys. The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

**Licence:** the image is not covered by the licence of this package. RustFS is published under the Apache License 2.0;
the image is built on Alpine Linux and holds further software under its own licences.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
