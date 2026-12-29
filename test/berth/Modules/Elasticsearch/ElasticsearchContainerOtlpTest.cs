// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Elasticsearch;

public sealed class ElasticsearchContainerOtlpTest : IAsyncLifetime
{
	private readonly ElasticsearchContainer _elasticsearchContainer = new ElasticsearchBuilder(TestSession.GetImageFromDockerfile()).Build();

	public async ValueTask InitializeAsync() => await _elasticsearchContainer.StartAsync()
			.ConfigureAwait(false);

	public ValueTask DisposeAsync() => _elasticsearchContainer.DisposeAsync();

	// # --8<-- [start:UseElasticsearchOtlpEndpoint]
	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task OtlpExportSpanIsIngested()
	{
		// Given
		using ElasticsearchHttpClientFactory httpClientFactory = await ElasticsearchHttpClientFactory.CreateAsync(_elasticsearchContainer, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		using HttpClient httpClient = httpClientFactory.CreateHttpClient();

		string spansJson = string.Empty;

		string serviceName = Guid.NewGuid().ToString("D");

		string spanName = Guid.NewGuid().ToString("D");

		ResourceBuilder resourceBuilder = ResourceBuilder.CreateDefault().AddService(serviceName);

		var otlpExporterConfiguration = new Dictionary<string, string?>
		{
			{ "OTEL_EXPORTER_OTLP_ENDPOINT", _elasticsearchContainer.GetOtlpEndpoint() },
			{ "OTEL_EXPORTER_OTLP_PROTOCOL", "http/protobuf" },
		};

		IConfigurationRoot configuration = new ConfigurationBuilder()
			.AddInMemoryCollection(otlpExporterConfiguration)
			.Build();

		TracerProviderBuilder tracerProviderBuilder = Sdk
			.CreateTracerProviderBuilder()
			.SetResourceBuilder(resourceBuilder)
			.AddSource(serviceName)
			.AddOtlpExporter(options => options.HttpClientFactory = () => httpClient)
			.ConfigureServices(services => services.AddSingleton<IConfiguration>(configuration));

		// When
		using (TracerProvider _ = tracerProviderBuilder.Build())
		{
			using var activitySource = new ActivitySource(serviceName);
			using Activity? activity = activitySource.StartActivity(spanName);
			Assert.NotNull(activity);
			activity.SetTag("test.key", "test-value");
		}

		async Task<bool> spanIsIndexed()
		{
			using HttpResponseMessage httpResponseMessage = await httpClient.PostAsync(new Uri("/traces-*/_refresh", UriKind.Relative), null, TestContext.Current.CancellationToken)
				.ConfigureAwait(false);

			spansJson = await httpClient.GetStringAsync(new Uri("/traces-*/_search", UriKind.Relative), TestContext.Current.CancellationToken)
				.ConfigureAwait(false);

			return spansJson.Contains(spanName, StringComparison.Ordinal);
		}

		await WaitStrategy.WaitUntilAsync(spanIsIndexed, TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(1), ct: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Contains(serviceName, spansJson, StringComparison.CurrentCulture);
		Assert.Contains(spanName, spansJson, StringComparison.CurrentCulture);
	}
	// # --8<-- [end:UseElasticsearchOtlpEndpoint]
}
