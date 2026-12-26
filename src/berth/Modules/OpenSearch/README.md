# GoldBull.Berth.Modules.OpenSearch

A throwaway OpenSearch container for tests. The package is built on `GoldBull.Berth` and is based on a modified copy of
the OpenSearch module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
OpenSearchContainer openSearch = new OpenSearchBuilder("opensearchproject/opensearch:2.12.0").Build();

await openSearch.StartAsync(cancellationToken);

string connectionString = openSearch.GetConnectionString();
NetworkCredential credentials = openSearch.GetCredentials();
```

The server uses TLS with a self-signed demonstration certificate, so a client has to accept it. `WithSecurityEnabled(false)`
turns TLS and authentication off. Images before 2.12.0 always use the password `admin`. A container engine with the
`docker` command line has to be installed.
