// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

// # --8<-- [start:ConfigureRedisContainer]
namespace GoldBull.Berth.Xunit.Example1;

public sealed partial class RedisContainerTest(ITestOutputHelper testOutputHelper)
	: ContainerTest<RedisBuilder, RedisContainer>(testOutputHelper)
{
	protected override RedisBuilder Configure() =>
		// 👇 Configure your container instance here.
		new("redis:7.0");
}
// # --8<-- [end:ConfigureRedisContainer]

[TestMethodOrderer(ordererType: typeof(GoldBull.Berth.XunitV3.AlphabeticalTestMethodOrderer))]
public sealed partial class RedisContainerTest
{
	// # --8<-- [start:RunTests]
	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task Test1()
	{
		// 👆 A new container instance is created and started before this method (test) runs.
		ConnectionMultiplexer redis = await ConnectionMultiplexer.ConnectAsync(Container.GetConnectionString());
		await using (redis.ConfigureAwait(true))
		{
			await redis.GetDatabase().StringSetAsync("key", "value");
			Assert.True(redis.IsConnected);
			// 👇 The created and started container is disposed of after this method (test) completes.
		}
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task Test2()
	{
		// 👆 A new container instance is created and started before this method (test) runs.
		ConnectionMultiplexer redis = await ConnectionMultiplexer.ConnectAsync(Container.GetConnectionString());
		await using (redis.ConfigureAwait(true))
		{
			RedisValue redisValue = await redis.GetDatabase().StringGetAsync("key");
			Assert.True(redisValue.IsNull);
			// 👇 The created and started container is disposed of after this method (test) completes.
		}
	}
	// # --8<-- [end:RunTests]
}
