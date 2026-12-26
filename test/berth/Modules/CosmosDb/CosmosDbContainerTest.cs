// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.CosmosDb;

public sealed class CosmosDbContainerTest : IAsyncLifetime
{
	private readonly CosmosDbContainer _cosmosDbContainer = new CosmosDbBuilder(TestSession.GetImageFromDockerfile()).Build();

	public async ValueTask InitializeAsync()
	{
		await _cosmosDbContainer.StartAsync()
			.ConfigureAwait(false);
	}

	public ValueTask DisposeAsync()
	{
		return _cosmosDbContainer.DisposeAsync();
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task AccountPropertiesIdReturnsLocalhost()
	{
		// Given
		using var httpClient = _cosmosDbContainer.HttpClient;

		var cosmosClientOptions = new CosmosClientOptions();
		cosmosClientOptions.ConnectionMode = CosmosConnectionMode.Gateway;
		cosmosClientOptions.HttpClientFactory = () => httpClient;

		using var cosmosClient = new CosmosClient(_cosmosDbContainer.GetConnectionString(), cosmosClientOptions);

		// When
		var accountProperties = await cosmosClient.ReadAccountAsync()
			.ConfigureAwait(true);

		// Then
		Assert.Equal("cosmosdev", accountProperties.Id);
		Assert.Equal(_cosmosDbContainer.GetConnectionString(), _cosmosDbContainer.GetConnectionString(BerthConnectionMode.Host));
	}
}
