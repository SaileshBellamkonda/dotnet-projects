// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

// Explicit, so that nothing starts the image unasked: running it accepts the license agreement of Couchbase.
namespace GoldBull.Berth.Modules.Couchbase;

public sealed class CouchbaseContainerTest : IAsyncLifetime
{
	private readonly CouchbaseContainer _couchbaseContainer = new CouchbaseBuilder(TestSession.GetImageFromDockerfile()).Build();

	public async ValueTask InitializeAsync()
	{
		await _couchbaseContainer.StartAsync()
			.ConfigureAwait(false);
	}

	public ValueTask DisposeAsync()
	{
		return _couchbaseContainer.DisposeAsync();
	}

	[Fact(Explicit = true)]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task GetBucketReturnsDefaultBucket()
	{
		// Given
		var clusterOptions = new ClusterOptions();
		clusterOptions.ConnectionString = _couchbaseContainer.GetConnectionString();
		_ = clusterOptions.WithPasswordAuthentication(CouchbaseBuilder.DEFAULT_USERNAME, CouchbaseBuilder.DEFAULT_PASSWORD);

		var cluster = await Cluster.ConnectAsync(clusterOptions, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// When
		var ping = await cluster.PingAsync()
			.ConfigureAwait(true);

		var bucket = await cluster.BucketAsync(_couchbaseContainer.Buckets.Single().Name)
			.ConfigureAwait(true);

		// Then
		Assert.NotEmpty(ping.Id);
		Assert.NotEmpty(ping.Services);
		Assert.NotEmpty(bucket.Name);
		Assert.Equal(_couchbaseContainer.GetConnectionString(), _couchbaseContainer.GetConnectionString(ConnectionMode.Host));
	}
}
