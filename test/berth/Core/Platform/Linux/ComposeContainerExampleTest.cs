// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

// The compose files are indented with tabs here, as this repository requires; YAML takes spaces, so each is replaced before writing.
namespace GoldBull.Berth.Platform.Linux;

public sealed class ComposeContainerExampleTest : IAsyncLifetime
{
	private const string WEB_SERVICE_NAME = "web";

	private const string WORKER_SERVICE_NAME = "worker";

	private const ushort WEB_SERVICE_PORT = 80;

	// # --8<-- [start:CreateComposeContainer]
	private readonly ComposeContainer _composeContainer;

	public ComposeContainerExampleTest()
	{
		RuntimeSkips.IfNoNetworkAliases();

		string composeFileDirectoryPath = Directory.CreateDirectory(Path.Combine(TestSession.TempDirectoryPath, Guid.NewGuid().ToString("D"))).FullName;

		string composeFilePath = Path.Combine(composeFileDirectoryPath, "compose.yml");

		File.WriteAllText(composeFilePath, $"""
			services:
				{WEB_SERVICE_NAME}:
					image: "{CommonImages.Nginx.FullName}"
					ports:
						- "{WEB_SERVICE_PORT}"
				{WORKER_SERVICE_NAME}:
					image: "{CommonImages.Alpine.FullName}"
					command: ["/bin/sh", "-c", "echo Ready; sleep infinity"]
			""".Replace("\t", "  ", StringComparison.Ordinal));

		IWaitForContainerOS webServiceIsReady = Wait.ForUnixContainer()
			.UntilHttpRequestIsSucceeded(request => request.ForPath("/").ForPort(WEB_SERVICE_PORT));

		IWaitForContainerOS workerServiceIsReady = Wait.ForUnixContainer()
			.UntilMessageIsLogged("Ready");

		_composeContainer = new ComposeBuilder()
			.WithComposeFile(composeFilePath)
			.WithExposedService(WEB_SERVICE_NAME, WEB_SERVICE_PORT, webServiceIsReady)
			.WaitingFor(WORKER_SERVICE_NAME, workerServiceIsReady)
			.Build();
	}
	// # --8<-- [end:CreateComposeContainer]

	public async ValueTask InitializeAsync() => await _composeContainer.StartAsync()
			.ConfigureAwait(false);

	public async ValueTask DisposeAsync() => await _composeContainer.DisposeAsync()
			.ConfigureAwait(false);

	[Fact]
	public async Task EstablishesConnectionToExposedService()
	{
		// # --8<-- [start:ConnectToExposedService]
		string serviceHost = _composeContainer.GetServiceHost(WEB_SERVICE_NAME, WEB_SERVICE_PORT);

		ushort servicePort = _composeContainer.GetServicePort(WEB_SERVICE_NAME, WEB_SERVICE_PORT);

		using var httpClient = new HttpClient();
		httpClient.BaseAddress = new UriBuilder(Uri.UriSchemeHttp, serviceHost, servicePort).Uri;

		using HttpResponseMessage httpResponse = await httpClient.GetAsync(new Uri("/", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);
		// # --8<-- [end:ConnectToExposedService]

		Assert.Equal(HttpStatusCode.OK, httpResponse.StatusCode);
	}

	[Fact]
	public async Task ReadsLogsOfNonExposedService()
	{
		// # --8<-- [start:GetServiceContainer]
		IContainer workerContainer = _composeContainer.GetServiceContainer(WORKER_SERVICE_NAME);

		(string? stdout, string _) = await workerContainer.GetLogsAsync(ct: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);
		// # --8<-- [end:GetServiceContainer]

		Assert.Contains("Ready", stdout, StringComparison.CurrentCulture);
	}
}
