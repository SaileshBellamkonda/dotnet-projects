// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Typesense;

public sealed class TypesenseContainerTest : IAsyncLifetime
{
	private readonly TypesenseContainer _typesenseContainer = new TypesenseBuilder(TestSession.GetImageFromDockerfile()).Build();

	public async ValueTask InitializeAsync() => await _typesenseContainer.StartAsync()
			.ConfigureAwait(false);

	public ValueTask DisposeAsync() => _typesenseContainer.DisposeAsync();

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task GetCollectionsReturnsEmptyArray()
	{
		// Given
		using var httpClient = new HttpClient();
		httpClient.DefaultRequestHeaders.Add("X-TYPESENSE-API-KEY", TypesenseBuilder.DEFAULT_API_KEY);
		httpClient.BaseAddress = new Uri(_typesenseContainer.GetBaseAddress());

		// When
		using HttpResponseMessage httpResponse = await httpClient.GetAsync(new Uri("/collections", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		string response = await httpResponse.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal("[]", response);
		Assert.Equal(_typesenseContainer.GetBaseAddress(), _typesenseContainer.GetConnectionString());
	}
}
