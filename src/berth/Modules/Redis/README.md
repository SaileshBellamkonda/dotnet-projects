# GoldBull.Berth.Modules.Redis

A throwaway Redis container for tests. The package is built on `GoldBull.Berth` and is based on a modified copy of
the Redis module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
RedisContainer redis = new RedisBuilder("redis:7.0.15").Build();

await redis.StartAsync(cancellationToken);

string connectionString = redis.GetConnectionString();
```

A container engine with the `docker` command line has to be installed.
