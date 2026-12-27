// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Consul;

public sealed class ConsulContainerTest : IAsyncLifetime
{
	private readonly ConsulContainer _consulContainer = new ConsulBuilder(TestSession.GetImageFromDockerfile()).Build();

	public async ValueTask InitializeAsync()
	{
		await _consulContainer.StartAsync()
			.ConfigureAwait(false);
	}

	public ValueTask DisposeAsync()
	{
		return _consulContainer.DisposeAsync();
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task GetItemReturnsPutItem()
	{
		// Given
		const string helloWorld = "Hello, World!";

		string key = Guid.NewGuid().ToString("D");

		KVPair expected = new KVPair(key);
		expected.Value = Encoding.Default.GetBytes(helloWorld);

		ConsulClientConfiguration consulClientConfiguration = new ConsulClientConfiguration();
		consulClientConfiguration.Address = new Uri(_consulContainer.GetBaseAddress());

		using ConsulClient consulClient = new ConsulClient(consulClientConfiguration);

		// When
		_ = await consulClient.KV.Put(expected, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		QueryResult<KVPair> actual = await consulClient.KV.Get(key, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(HttpStatusCode.OK, actual.StatusCode);
		Assert.Equal(helloWorld, Encoding.Default.GetString(actual.Response.Value));
		Assert.Equal(_consulContainer.GetBaseAddress(), _consulContainer.GetConnectionString());
	}
}
