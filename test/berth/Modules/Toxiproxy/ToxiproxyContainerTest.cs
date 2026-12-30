// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Toxiproxy;

public sealed class ToxiproxyContainerTest : IAsyncLifetime
{
	private const string REDIS_NETWORK_ALIAS = "redis-container";

	// # --8<-- [start:CreateToxiproxyContainer]
	private readonly INetwork _network = new NetworkBuilder().Build();

	private readonly RedisContainer _redisContainer;

	private readonly ToxiproxyContainer _toxiproxyContainer;

	public ToxiproxyContainerTest()
	{
		_redisContainer = new RedisBuilder("redis:7.0")
			.WithNetwork(_network)
			.WithNetworkAliases(REDIS_NETWORK_ALIAS)
			.Build();

		_toxiproxyContainer = new ToxiproxyBuilder(TestSession.GetImageFromDockerfile())
			.WithNetwork(_network)
			.Build();
	}

	public async ValueTask InitializeAsync()
	{
		await _redisContainer.StartAsync()
			.ConfigureAwait(false);

		await _toxiproxyContainer.StartAsync()
			.ConfigureAwait(false);
	}

	public async ValueTask DisposeAsync()
	{
		await _toxiproxyContainer.DisposeAsync()
			.ConfigureAwait(false);

		await _redisContainer.DisposeAsync()
			.ConfigureAwait(false);

		await _network.DisposeAsync()
			.ConfigureAwait(false);
	}
	// # --8<-- [end:CreateToxiproxyContainer]

	// # --8<-- [start:UseToxiproxyContainer]
	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task LatencyToxicIncreasesResponseTime()
	{
		// Given

		// The Toxiproxy module initializes 32 ports during startup that we can
		// use to configure the proxy and redirect traffic.
		const ushort redisProxyPort = ToxiproxyBuilder.FIRST_PROXIED_PORT;

		const string key = "key";

		const string value = "value";

		// GetMappedPublicPort() retrieves the first bound port, which corresponds
		// to Toxiproxy's control port.
		using Connection connection = new(_toxiproxyContainer.Hostname, _toxiproxyContainer.GetMappedPublicPort());
		Client client = connection.Client();

		// The proxy configuration forwards traffic from the test host to the
		// Toxiproxy container and then to the Redis container.
		// # --8<-- [start:ProxyConfiguration]
		Proxy proxy = new()
		{
			Name = "redis",
			Enabled = true,
			Listen = "0.0.0.0:" + redisProxyPort,
			Upstream = REDIS_NETWORK_ALIAS + ":6379"
		};

		Proxy redisProxy = await client.AddAsync(proxy)
			.ConfigureAwait(true);
		// # --8<-- [end:ProxyConfiguration]

		// Don't establish a connection directly to the Redis container.
		// Instead, connect through the Toxiproxy container using the first of
		// the 32 ports initialized during the Toxiproxy module startup.
		// # --8<-- [start:ConnectThroughToxiproxy]
		string connectionString = new UriBuilder("redis", _toxiproxyContainer.Hostname, _toxiproxyContainer.GetMappedPublicPort(redisProxyPort)).Uri.Authority;
		// # --8<-- [end:ConnectThroughToxiproxy]

		ConnectionMultiplexer redis = await ConnectionMultiplexer.ConnectAsync(connectionString)
			.ConfigureAwait(true);
		await using (redis.ConfigureAwait(true))
		{
			IDatabase db = redis.GetDatabase();

			await db.StringSetAsync(key, value)
				.ConfigureAwait(true);

			// When
			double latencyWithoutToxic = await MeasureLatencyAsync(db, key, value)
				.ConfigureAwait(true);

			// Apply the toxic to the proxy. In this case, add additional
			// latency to the downstream traffic.
			// # --8<-- [start:ToxicConfiguration]
			LatencyToxic latencyToxic = new()
			{
				Name = "latency_downstream",
				Stream = ToxicDirection.DownStream,
				Toxicity = 1
			};
			latencyToxic.Attributes.Latency = 1100;
			latencyToxic.Attributes.Jitter = 100;

			await redisProxy.AddAsync(latencyToxic)
				.ConfigureAwait(true);
			// # --8<-- [end:ToxicConfiguration]

			double latencyWithToxic = await MeasureLatencyAsync(db, key, value)
				.ConfigureAwait(true);

			// Then
			Assert.InRange(latencyWithoutToxic, 0, 250);
			Assert.InRange(latencyWithToxic, 1000, 1500);
		}
	}
	// # --8<-- [end:UseToxiproxyContainer]

	private static async Task<double> MeasureLatencyAsync(IDatabase db, string key, string expectedValue)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();

		RedisValue value = await db.StringGetAsync(key)
			.ConfigureAwait(true);

		stopwatch.Stop();

		Assert.Equal(expectedValue, value);

		return stopwatch.Elapsed.TotalMilliseconds;
	}
}
