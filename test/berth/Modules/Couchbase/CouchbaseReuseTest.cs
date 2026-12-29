// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

// Explicit, so that nothing starts the image unasked: running it accepts the license agreement of Couchbase.
using Couchbase.Diagnostics;

namespace GoldBull.Berth.Modules.Couchbase;

public sealed class CouchbaseReuseTest : IAsyncLifetime
{
	private readonly string _labelKey = Guid.NewGuid().ToString("D");

	private readonly string _labelValue = Guid.NewGuid().ToString("D");

	private readonly List<CouchbaseContainer> _containers = [];

	public async ValueTask InitializeAsync()
	{
		for (int _ = 0; _ < 3; _++)
		{
			CouchbaseContainer container = new CouchbaseBuilder(TestSession.GetImageFromDockerfile())
				.WithLabel(_labelKey, _labelValue)
				.WithReuse(true)
				.Build();

			await container.StartAsync()
				.ConfigureAwait(false);

			_containers.Add(container);
		}
	}

	public async ValueTask DisposeAsync() => await Task.WhenAll(_containers
			.Take(1)
			.Select(container =>
			{
				// We do not want to leak resources, but `WithCleanUp(true)` cannot be used
				// alongside `WithReuse(true)`. As a workaround, we set the `SessionId` using
				// reflection afterward to delete the container.
				container.AsDynamic()._configuration.SessionId = ResourceCleanup.DefaultSessionId;
				return container.DisposeAsync().AsTask();
			}))
			.ConfigureAwait(false);

	[Fact(Explicit = true)]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task ReusesSameContainerAcrossMultipleStarts()
	{
		// Given
		CouchbaseContainer couchbaseContainer = _containers[^1];

		var clusterOptions = new ClusterOptions
		{
			ConnectionString = couchbaseContainer.GetConnectionString()
		};
		_ = clusterOptions.WithPasswordAuthentication(CouchbaseBuilder.DEFAULT_USERNAME, CouchbaseBuilder.DEFAULT_PASSWORD);

		// When
		ICluster cluster = await Cluster.ConnectAsync(clusterOptions, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		await using ConfiguredAsyncDisposable disposable = cluster.ConfigureAwait(true);

		IPingReport ping = await cluster.PingAsync()
			.ConfigureAwait(true);

		IBucket bucket = await cluster.BucketAsync(couchbaseContainer.Buckets.Single().Name)
			.ConfigureAwait(true);

		// Then
		Assert.NotEmpty(ping.Id);
		Assert.NotEmpty(ping.Services);
		Assert.NotEmpty(bucket.Name);
		Assert.Single(_containers.Select(container => container.Id).Distinct());
	}
}
