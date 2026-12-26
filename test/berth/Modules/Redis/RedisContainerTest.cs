// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.Redis;

[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class RedisContainerTest : IAsyncLifetime
{
	// # --8<-- [start:UseRedisContainer]
	private readonly RedisContainer _redisContainer = new RedisBuilder(TestSession.GetImageFromDockerfile()).Build();

	public async ValueTask InitializeAsync()
	{
		await _redisContainer.StartAsync()
			.ConfigureAwait(false);
	}

	public ValueTask DisposeAsync()
	{
		return _redisContainer.DisposeAsync();
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public void ConnectionStateReturnsOpen()
	{
		using var connection = ConnectionMultiplexer.Connect(_redisContainer.GetConnectionString());
		Assert.True(connection.IsConnected);
		Assert.Equal(_redisContainer.GetConnectionString(), _redisContainer.GetConnectionString(ConnectionMode.Host));
	}
	// # --8<-- [end:UseRedisContainer]

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task ExecScriptReturnsSuccessful()
	{
		// Given
		const string scriptContent = "return 'Hello, scripting!'";

		// When
		var execResult = await _redisContainer.ExecScriptAsync(scriptContent, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.True(0L.Equals(execResult.ExitCode), execResult.Stderr);
		Assert.True("Hello, scripting!\n".Equals(execResult.Stdout, System.StringComparison.Ordinal), execResult.Stdout);
		Assert.Empty(execResult.Stderr);
	}
}
