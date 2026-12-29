// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.AspireDashboard;

public sealed class AspireDashboardContainerTest : IAsyncLifetime
{
	// # --8<-- [start:UseAspireDashboardContainer]
	private readonly AspireDashboardContainer _aspireDashboardContainer = new AspireDashboardBuilder(TestSession.GetImageFromDockerfile()).Build();

	private readonly string _serviceName = Guid.NewGuid().ToString("D");

	private readonly string _spanName = Guid.NewGuid().ToString("D");

	public async ValueTask InitializeAsync() => await _aspireDashboardContainer.StartAsync()
			.ConfigureAwait(false);

	public ValueTask DisposeAsync() => _aspireDashboardContainer.DisposeAsync();

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task GetDashboardReturnsHttpStatusCodeOk()
	{
		// Given
		using var httpClient = new HttpClient();
		httpClient.BaseAddress = new Uri(_aspireDashboardContainer.GetDashboardAddress());

		// When
		using HttpResponseMessage httpResponse = await httpClient.GetAsync(new Uri("/", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(HttpStatusCode.OK, httpResponse.StatusCode);
		Assert.Equal(_aspireDashboardContainer.GetDashboardAddress(), _aspireDashboardContainer.GetConnectionString());
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public Task OtlpExportOverGrpcSpanIsIngested()
	{
		var endpoint = new Uri(_aspireDashboardContainer.GetOtlpGrpcAddress());
		return ExportAndAssertSpanIngestedAsync(endpoint, OtlpExportProtocol.Grpc);
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public Task OtlpExportOverHttpSpanIsIngested()
	{
		var endpoint = new Uri(new Uri(_aspireDashboardContainer.GetOtlpHttpAddress()), "/v1/traces");
		return ExportAndAssertSpanIngestedAsync(endpoint, OtlpExportProtocol.HttpProtobuf);
	}

	private async Task ExportAndAssertSpanIngestedAsync(Uri endpoint, OtlpExportProtocol protocol)
	{
		// Given
		using var httpClient = new HttpClient();
		httpClient.BaseAddress = new Uri(_aspireDashboardContainer.GetDashboardAddress());

		ResourceBuilder resourceBuilder = ResourceBuilder
			.CreateDefault()
			.AddService(_serviceName);

		TracerProviderBuilder tracerProviderBuilder = Sdk
			.CreateTracerProviderBuilder()
			.SetResourceBuilder(resourceBuilder)
			.AddSource(_serviceName)
			.AddOtlpExporter(options =>
			{
				options.Endpoint = endpoint;
				options.Protocol = protocol;
			});

		// When
		using (TracerProvider _ = tracerProviderBuilder.Build())
		{
			using var activitySource = new ActivitySource(_serviceName);
			using Activity? activity = activitySource.StartActivity(_spanName);
			// The listener of the tracer provider samples every span, so the activity is there.
			activity!.SetTag("test.key", "test-value");
		}

		// Then
		string spansJson = await httpClient.GetStringAsync(new Uri("/api/telemetry/spans", UriKind.Relative))
			.ConfigureAwait(true);

		using var jsonDocument = JsonDocument.Parse(spansJson);
		int totalCount = jsonDocument.RootElement.GetProperty("totalCount").GetInt32();

		Assert.Equal(1, totalCount);
		Assert.Contains(_serviceName, spansJson, StringComparison.CurrentCulture);
		Assert.Contains(_spanName, spansJson, StringComparison.CurrentCulture);
	}
	// # --8<-- [end:UseAspireDashboardContainer]
}
