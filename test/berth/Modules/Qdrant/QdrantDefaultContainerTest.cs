// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.Qdrant;

public sealed class QdrantDefaultContainerTest : IAsyncLifetime
{
	// # --8<-- [start:UseQdrantContainer]
	private readonly QdrantContainer _qdrantContainer = new QdrantBuilder(TestSession.GetImageFromDockerfile()).Build();

	public async ValueTask InitializeAsync()
	{
		await _qdrantContainer.StartAsync()
			.ConfigureAwait(false);
	}

	public ValueTask DisposeAsync()
	{
		return _qdrantContainer.DisposeAsync();
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task HealthReturnsValidResponse()
	{
		// Given
		using var client = new QdrantClient(new Uri(_qdrantContainer.GetGrpcConnectionString()));

		// When
		var response = await client.HealthAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.NotEmpty(response.Title);
		Assert.Equal(_qdrantContainer.GetHttpConnectionString(), _qdrantContainer.GetConnectionString());
	}
	// # --8<-- [end:UseQdrantContainer]

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task GetRootEndpointReturnsHttpStatusCodeOk()
	{
		// Given
		using var httpClient = new HttpClient();
		httpClient.BaseAddress = new Uri(_qdrantContainer.GetHttpConnectionString());

		// When
		using var httpResponse = await httpClient.GetAsync(new Uri("/", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(HttpStatusCode.OK, httpResponse.StatusCode);
	}
}
