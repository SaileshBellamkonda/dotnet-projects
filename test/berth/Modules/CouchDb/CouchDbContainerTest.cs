// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.CouchDb;

public sealed class CouchDbContainerTest : IAsyncLifetime
{
	private readonly CouchDbContainer _couchDbContainer = new CouchDbBuilder(TestSession.GetImageFromDockerfile()).Build();

	public async ValueTask InitializeAsync()
	{
		await _couchDbContainer.StartAsync()
			.ConfigureAwait(false);
	}

	public ValueTask DisposeAsync()
	{
		return _couchDbContainer.DisposeAsync();
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task PutDatabaseReturnsHttpStatusCodeCreated()
	{
		// Given
		Uri server = new(_couchDbContainer.GetConnectionString());

		using HttpClient client = new();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(Uri.UnescapeDataString(server.UserInfo))));

		// When
		using HttpResponseMessage database = await client.PutAsync(new Uri(server, "db"), null, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(HttpStatusCode.Created, database.StatusCode);
		Assert.Equal(_couchDbContainer.GetConnectionString(), _couchDbContainer.GetConnectionString(ConnectionMode.Host));
	}
}
