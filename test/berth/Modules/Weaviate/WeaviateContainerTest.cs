// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.Weaviate;

public sealed class WeaviateContainerTest : IAsyncLifetime
{
	private readonly WeaviateContainer _weaviateContainer = new WeaviateBuilder(TestSession.GetImageFromDockerfile()).Build();

	public async ValueTask InitializeAsync()
	{
		await _weaviateContainer.StartAsync()
			.ConfigureAwait(false);
	}

	public ValueTask DisposeAsync()
	{
		return _weaviateContainer.DisposeAsync();
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task GetSchemaReturnsHttpStatusCodeOk()
	{
		// Given
		using var httpClient = new HttpClient();
		httpClient.BaseAddress = new Uri(_weaviateContainer.GetBaseAddress());

		// When
		using var httpResponse = await httpClient.GetAsync(new Uri("v1/schema", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(HttpStatusCode.OK, httpResponse.StatusCode);
		Assert.Equal(_weaviateContainer.GetBaseAddress(), _weaviateContainer.GetConnectionString());
	}
}
