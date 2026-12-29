// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

using ArangoDBNetStandard.DatabaseApi.Models;

namespace GoldBull.Berth.Modules.ArangoDb;

public sealed class ArangoDbContainerTest : IAsyncLifetime
{
	private readonly ArangoDbContainer _arangoDbContainer = new ArangoDbBuilder(TestSession.GetImageFromDockerfile()).Build();

	public async ValueTask InitializeAsync() => await _arangoDbContainer.StartAsync()
			.ConfigureAwait(false);

	public ValueTask DisposeAsync() => _arangoDbContainer.DisposeAsync();

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task RetrievesDatabases()
	{
		// Given
		Uri address = new(_arangoDbContainer.GetTransportAddress());

		using HttpApiTransport transport = HttpApiTransport.UsingBasicAuth(address, ArangoDbBuilder.DEFAULT_USERNAME, ArangoDbBuilder.DEFAULT_PASSWORD);

		using ArangoDBClient client = new(transport);

		// When
		GetDatabasesResponse response = await client.Database.GetDatabasesAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(HttpStatusCode.OK, response.Code);
		Assert.Equal(_arangoDbContainer.GetTransportAddress(), _arangoDbContainer.GetConnectionString());
	}
}
