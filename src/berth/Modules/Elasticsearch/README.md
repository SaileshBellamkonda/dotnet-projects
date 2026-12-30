# GoldBull.Berth.Modules.Elasticsearch

A throwaway Elasticsearch container for tests. The package is built on `GoldBull.Berth` and is based on a modified copy
of the Elasticsearch module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

**Licence:** the `elasticsearch` images are Elastic's distribution under the Elastic License 2.0, which is not an open
source licence. The module sets no option that accepts it: using an image is using Elasticsearch under that licence, so
read it before you use one.

```csharp
ElasticsearchContainer elasticsearch = new ElasticsearchBuilder("elasticsearch:9.5.2@sha256:38198f65c5ed1313b2bc490bf913c6fe46e512d38e70af4e3b4e8e648af4ed42").Build();

await elasticsearch.StartAsync(cancellationToken);

string connectionString = elasticsearch.GetConnectionString();
using X509Certificate2 certificateAuthority = await elasticsearch.GetCertificateAsync(cancellationToken);
```

The server uses TLS with a certificate authority of its own, which `GetCertificateAsync` returns. It runs as a single
node with 2 GiB of heap, so the container engine needs that much memory to spare. The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
