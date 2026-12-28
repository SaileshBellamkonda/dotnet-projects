// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Xunit.Example2;

// # --8<-- [start:ConfigureRedisContainer]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
[UsedImplicitly]
public sealed class RedisContainerFixture(IMessageSink messageSink)
	: ContainerFixture<RedisBuilder, RedisContainer>(messageSink)
{
	protected override RedisBuilder Configure()
	{
		return new RedisBuilder("redis:7.0");
	}
}
// # --8<-- [end:ConfigureRedisContainer]

// # --8<-- [start:InjectContainerFixture]
public sealed partial class RedisContainerTest(RedisContainerFixture fixture)
	: IClassFixture<RedisContainerFixture>;
// # --8<-- [end:InjectContainerFixture]

[TestMethodOrderer(ordererType: typeof(GoldBull.Berth.Xunit.Tests.AlphabeticalTestMethodOrderer))]
public sealed partial class RedisContainerTest
{
	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public void ImageShouldMatchDefaultModuleImage()
	{
#pragma warning disable CS0618 // The copied test uses the obsolete member.
		Assert.Equal(RedisBuilder.RedisImage, fixture.Container.Image.FullName);
#pragma warning restore CS0618
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task Test1()
	{
		using var redis = await ConnectionMultiplexer.ConnectAsync(fixture.Container.GetConnectionString());
		await redis.GetDatabase().StringSetAsync("key", "value");
		Assert.True(redis.IsConnected);
	}

	// # --8<-- [start:RunTests]
	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task Test2()
	{
		using var redis = await ConnectionMultiplexer.ConnectAsync(fixture.Container.GetConnectionString());
		var redisValue = await redis.GetDatabase().StringGetAsync("key");
		Assert.Equal("value", redisValue);
	}
	// # --8<-- [end:RunTests]
}
