# GoldBull.Berth

Throwaway containers for tests, described with a fluent builder API. The package is based on a modified copy of
[Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

The builders are in `GoldBull.Berth.Builders`, and a container, network, volume or image starts from them:

```csharp
IContainer container = new ContainerBuilder("nginx:1.29")
	.WithPortBinding(80, true)
	.Build();

await container.StartAsync(cancellationToken);
```

Containers run on a Docker engine, which the package drives with the `docker` command line, so `docker` has to be
installed.
