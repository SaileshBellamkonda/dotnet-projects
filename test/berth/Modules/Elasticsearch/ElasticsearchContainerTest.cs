// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Elasticsearch;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
public abstract class ElasticsearchContainerTest : IAsyncLifetime
{
	private readonly ElasticsearchContainer _elasticsearchContainer;

	private ElasticsearchContainerTest(ElasticsearchContainer elasticsearchContainer)
	{
		_elasticsearchContainer = elasticsearchContainer;
	}

	// # --8<-- [start:UseElasticsearchContainer]
	public async ValueTask InitializeAsync() => await _elasticsearchContainer.StartAsync()
			.ConfigureAwait(false);

	public async ValueTask DisposeAsync()
	{
		await DisposeAsyncCore()
			.ConfigureAwait(false);

		GC.SuppressFinalize(this);
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task PingReturnsValidResponse()
	{
		// Given
		using X509Certificate2 caCertificate = await _elasticsearchContainer.GetCertificateAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		var connectionString = new Uri(_elasticsearchContainer.GetConnectionString());

		using var clientSettings = new ElasticsearchClientSettings(connectionString);
		clientSettings.ServerCertificateValidationCallback(CertificateValidations.AuthorityIsRoot(caCertificate));

		var client = new ElasticsearchClient(clientSettings);

		// When
		PingResponse response = await client.PingAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.True(response.IsValidResponse);
		Assert.Equal(_elasticsearchContainer.GetConnectionString(), _elasticsearchContainer.GetConnectionString(ConnectionMode.Host));
	}
	// # --8<-- [end:UseElasticsearchContainer]

	// # --8<-- [start:UseElasticsearchCertificate]
	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task ClusterHealthReturnsValidResponse()
	{
		// Given
		using ElasticsearchHttpClientFactory httpClientFactory = await ElasticsearchHttpClientFactory.CreateAsync(_elasticsearchContainer, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		using HttpClient httpClient = httpClientFactory.CreateHttpClient();

		// When
		using HttpResponseMessage httpResponseMessage = await httpClient.GetAsync(new Uri("/_cluster/health", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(HttpStatusCode.OK, httpResponseMessage.StatusCode);
	}
	// # --8<-- [end:UseElasticsearchCertificate]

	protected virtual ValueTask DisposeAsyncCore() => _elasticsearchContainer.DisposeAsync();

	// # --8<-- [start:CreateElasticsearchContainer]
	[UsedImplicitly]
	public sealed class ElasticsearchDefaultConfiguration : ElasticsearchContainerTest
	{
		public ElasticsearchDefaultConfiguration()
			: base(new ElasticsearchBuilder(TestSession.GetImageFromDockerfile()).Build())
		{
		}
	}

	[UsedImplicitly]
	public sealed class ElasticsearchAuthConfiguration : ElasticsearchContainerTest
	{
		public ElasticsearchAuthConfiguration()
			: base(new ElasticsearchBuilder(TestSession.GetImageFromDockerfile()).WithPassword("some-password").Build())
		{
		}
	}
	// # --8<-- [end:CreateElasticsearchContainer]
}
