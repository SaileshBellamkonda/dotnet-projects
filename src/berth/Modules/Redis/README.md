# GoldBull.Berth.Modules.Redis

A throwaway Redis container for tests. The package is built on `GoldBull.Berth` and is based on a modified copy of
the Redis module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
RedisContainer redis = new RedisBuilder("redis:7.0.15@sha256:352c1fdadc91926edda08f45aeb3f27f37194c2f14101229c0523a11195c96e3").Build();

await redis.StartAsync(cancellationToken);

string connectionString = redis.GetConnectionString();
```

The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
