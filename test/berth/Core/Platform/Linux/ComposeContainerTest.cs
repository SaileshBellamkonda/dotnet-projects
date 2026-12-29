// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

// The compose files are indented with tabs here, as this repository requires; YAML takes spaces, so each is replaced before writing.
namespace GoldBull.Berth.Platform.Linux;

public sealed class ComposeContainerTest : IAsyncLifetime
{
	private const string SERVICE_NAME = "web";

	private const ushort SERVICE_PORT = 80;

	private readonly ComposeContainer _composeContainer;

	public ComposeContainerTest()
	{
		RuntimeSkips.IfNoNetworkAliases();

		string composeFileDirectoryPath = Directory.CreateDirectory(Path.Combine(TestSession.TempDirectoryPath, Guid.NewGuid().ToString("D"))).FullName;

		string composeFilePath = Path.Combine(composeFileDirectoryPath, "compose.yml");

		// The service publishes its port to a random host port to cover the readiness
		// check that waits until the port bindings are mapped.
		File.WriteAllText(composeFilePath, $"""
			services:
				{SERVICE_NAME}:
					image: "{CommonImages.Nginx.FullName}"
					ports:
						- "{SERVICE_PORT}"
			""".Replace("\t", "  ", StringComparison.Ordinal));

		_composeContainer = new ComposeBuilder()
			.WithComposeFile(composeFilePath)
			.WithExposedService(SERVICE_NAME, SERVICE_PORT, Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request =>
				request.ForPath("/").ForPort(SERVICE_PORT)))
			.Build();
	}

	public async ValueTask InitializeAsync() => await _composeContainer.StartAsync()
			.ConfigureAwait(false);

	public async ValueTask DisposeAsync() => await _composeContainer.DisposeAsync()
			.ConfigureAwait(false);

	[Fact]
	public async Task EstablishesConnectionToExposedService()
	{
		// Given
		using var httpClient = new HttpClient();
		httpClient.BaseAddress = new UriBuilder(Uri.UriSchemeHttp, _composeContainer.GetServiceHost(SERVICE_NAME, SERVICE_PORT), _composeContainer.GetServicePort(SERVICE_NAME, SERVICE_PORT)).Uri;

		// When
		using HttpResponseMessage httpResponse = await httpClient.GetAsync(new Uri("/", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(HttpStatusCode.OK, httpResponse.StatusCode);
	}

	[Fact]
	public void ReturnsServiceContainer()
	{
		// Given
		IContainer serviceContainer = _composeContainer.GetServiceContainer(SERVICE_NAME);

		// When
		ushort mappedPublicPort = serviceContainer.GetMappedPublicPort(SERVICE_PORT);

		// Then
		Assert.Equal(ContainerStates.Running, serviceContainer.State);
		Assert.Equal(_composeContainer.GetServicePort(SERVICE_NAME, SERVICE_PORT), mappedPublicPort);
	}
}

public sealed class ComposeContainerScaledServiceTest : IAsyncLifetime
{
	private const string SERVICE_NAME = "web";

	private const ushort SERVICE_PORT = 80;

	private const ushort INSTANCES = 2;

	private readonly ComposeContainer _composeContainer;

	public ComposeContainerScaledServiceTest()
	{
		RuntimeSkips.IfNoNetworkAliases();

		string composeFileDirectoryPath = Directory.CreateDirectory(Path.Combine(TestSession.TempDirectoryPath, Guid.NewGuid().ToString("D"))).FullName;

		string composeFilePath = Path.Combine(composeFileDirectoryPath, "compose.yml");

		File.WriteAllText(composeFilePath, $"""
			services:
				{SERVICE_NAME}:
					image: "{CommonImages.Nginx.FullName}"
			""".Replace("\t", "  ", StringComparison.Ordinal));

		ComposeBuilder composeBuilder = new ComposeBuilder()
			.WithComposeFile(composeFilePath)
			.WithScaledService(SERVICE_NAME, INSTANCES);

		// Each instance gets its own ambassador port, and each instance runs its own
		// readiness check.
		composeBuilder = Enumerable.Range(1, INSTANCES)
			.Aggregate(composeBuilder, (builder, instance) => builder.WithExposedServiceInstance(SERVICE_NAME, (ushort)instance, SERVICE_PORT));

		_composeContainer = composeBuilder.Build();
	}

	public async ValueTask InitializeAsync() => await _composeContainer.StartAsync()
			.ConfigureAwait(false);

	public async ValueTask DisposeAsync() => await _composeContainer.DisposeAsync()
			.ConfigureAwait(false);

	[Fact]
	public void ResolvesEachServiceInstanceIndividually()
	{
		// Given
		IEnumerable<string> containerIds = Enumerable.Range(1, INSTANCES)
			.Select(instance => _composeContainer.GetServiceInstanceContainer(SERVICE_NAME, (ushort)instance).Id);

		// When
		IEnumerable<ushort> servicePorts = Enumerable.Range(1, INSTANCES)
			.Select(instance => _composeContainer.GetServiceInstancePort(SERVICE_NAME, (ushort)instance, SERVICE_PORT));

		// Then
		Assert.Equal(INSTANCES, containerIds.Distinct().Count());
		Assert.Equal(INSTANCES, servicePorts.Distinct().Count());
	}

	[Fact]
	public void ResolvesServiceNameToFirstInstance()
	{
		// Given
		IContainer serviceInstanceContainer = _composeContainer.GetServiceInstanceContainer(SERVICE_NAME, 1);
		ushort serviceInstancePort = _composeContainer.GetServiceInstancePort(SERVICE_NAME, 1, SERVICE_PORT);

		// When
		IContainer serviceContainer = _composeContainer.GetServiceContainer(SERVICE_NAME);
		ushort servicePort = _composeContainer.GetServicePort(SERVICE_NAME, SERVICE_PORT);

		// Then
		Assert.Equal(serviceInstanceContainer.Id, serviceContainer.Id);
		Assert.Equal(serviceInstancePort, servicePort);
	}

	[Theory]
	[InlineData((ushort)1)]
	[InlineData((ushort)2)]
	public async Task EstablishesConnectionToEachServiceInstance(ushort instance)
	{
		// Given
		using var httpClient = new HttpClient();
		httpClient.BaseAddress = new UriBuilder(Uri.UriSchemeHttp, _composeContainer.GetServiceInstanceHost(SERVICE_NAME, instance, SERVICE_PORT), _composeContainer.GetServiceInstancePort(SERVICE_NAME, instance, SERVICE_PORT)).Uri;

		// When
		using HttpResponseMessage httpResponse = await httpClient.GetAsync(new Uri("/", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(HttpStatusCode.OK, httpResponse.StatusCode);
	}
}

public sealed class ComposeContainerServiceNameWithInstanceSuffixTest : IAsyncLifetime
{
	// A Docker Compose service name may end with a dash and a number. It addresses
	// the service that carries the name, not the second instance of a service that
	// is named "web".
	private const string SERVICE_NAME = "web-2";

	private readonly ComposeContainer _composeContainer;

	public ComposeContainerServiceNameWithInstanceSuffixTest()
	{
		RuntimeSkips.IfNoNetworkAliases();

		string composeFileDirectoryPath = Directory.CreateDirectory(Path.Combine(TestSession.TempDirectoryPath, Guid.NewGuid().ToString("D"))).FullName;

		string composeFilePath = Path.Combine(composeFileDirectoryPath, "compose.yml");

		File.WriteAllText(composeFilePath, $"""
			services:
				{SERVICE_NAME}:
					image: "{CommonImages.Alpine.FullName}"
					command: ["/bin/sh", "-c", "echo Ready; sleep infinity"]
			""".Replace("\t", "  ", StringComparison.Ordinal));

		_composeContainer = new ComposeBuilder()
			.WithComposeFile(composeFilePath)
			.WaitingFor(SERVICE_NAME, Wait.ForUnixContainer().UntilMessageIsLogged("Ready"))
			.Build();
	}

	public async ValueTask InitializeAsync() => await _composeContainer.StartAsync()
			.ConfigureAwait(false);

	public async ValueTask DisposeAsync() => await _composeContainer.DisposeAsync()
			.ConfigureAwait(false);

	[Fact]
	public void ResolvesServiceNameThatEndsWithInstanceNumber()
	{
		// Given
		IContainer serviceContainer = _composeContainer.GetServiceContainer(SERVICE_NAME);

		// When
		ContainerStates state = serviceContainer.State;

		// Then
		Assert.Equal(ContainerStates.Running, state);
	}
}

[SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "The test calls the synchronous member on purpose.")]
public sealed class ComposeContainerServiceNotFoundTest
{
	public ComposeContainerServiceNotFoundTest()
	{
		RuntimeSkips.IfNoNetworkAliases();
	}

	[Fact]
	public async Task ThrowsWhenWaitStrategyReferencesUnknownService()
	{
		// Given
		string composeFileDirectoryPath = Directory.CreateDirectory(Path.Combine(TestSession.TempDirectoryPath, Guid.NewGuid().ToString("D"))).FullName;

		string composeFilePath = Path.Combine(composeFileDirectoryPath, "compose.yml");

		File.WriteAllText(composeFilePath, $"""
			services:
				app:
					image: "{CommonImages.Alpine.FullName}"
					command: ["/bin/sh", "-c", "sleep infinity"]
			""".Replace("\t", "  ", StringComparison.Ordinal));

		await using ComposeContainer composeContainer = new ComposeBuilder()
			.WithComposeFile(composeFilePath)
			.WaitingFor("aap", Wait.ForUnixContainer().UntilMessageIsLogged("Ready"))
			.Build();

		// When
		ComposeServiceNotFoundException exception = await Assert.ThrowsAsync<ComposeServiceNotFoundException>(() => composeContainer.StartAsync(TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		// Then
		Assert.Contains("'aap-1'", exception.Message, StringComparison.CurrentCulture);
	}
}

public sealed class ComposeContainerWaitingForTest : IAsyncLifetime
{
	private readonly ComposeContainer _composeContainer;

	public ComposeContainerWaitingForTest()
	{
		RuntimeSkips.IfNoNetworkAliases();

		string composeFileDirectoryPath = Directory.CreateDirectory(Path.Combine(TestSession.TempDirectoryPath, Guid.NewGuid().ToString("D"))).FullName;

		string composeFilePath = Path.Combine(composeFileDirectoryPath, "compose.yml");

		// The service does not publish or expose a port. Its readiness is only
		// observable through its log message.
		File.WriteAllText(composeFilePath, $"""
			services:
				app:
					image: "{CommonImages.Alpine.FullName}"
					command: ["/bin/sh", "-c", "sleep 1; echo Ready; sleep infinity"]
			""".Replace("\t", "  ", StringComparison.Ordinal));

		_composeContainer = new ComposeBuilder()
			.WithComposeFile(composeFilePath)
			.WaitingFor("app", Wait.ForUnixContainer().UntilMessageIsLogged("Ready"))
			.Build();
	}

	public async ValueTask InitializeAsync() => await _composeContainer.StartAsync()
			.ConfigureAwait(false);

	public async ValueTask DisposeAsync() => await _composeContainer.DisposeAsync()
			.ConfigureAwait(false);

	[Fact]
	public async Task WaitsForServiceWithoutExposedPort()
	{
		// Given
		IContainer serviceContainer = _composeContainer.GetServiceContainer("app");

		// When
		(string? stdout, string _) = await serviceContainer.GetLogsAsync(ct: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Contains("Ready", stdout, StringComparison.CurrentCulture);
		Assert.Throws<ComposeServiceNotExposedException>(() => _composeContainer.GetServicePort("app", 80));
	}
}

public sealed class ComposeContainerExitedServiceTest
{
	public ComposeContainerExitedServiceTest()
	{
		RuntimeSkips.IfNoNetworkAliases();
	}

	private static ComposeContainer BuildComposeContainer(int exitCode)
	{
		string composeFileDirectoryPath = Directory.CreateDirectory(Path.Combine(TestSession.TempDirectoryPath, Guid.NewGuid().ToString("D"))).FullName;

		string composeFilePath = Path.Combine(composeFileDirectoryPath, "compose.yml");

		// The app service depends on the completion of the migration service. Docker
		// Compose does not wait for a service that no other service depends on. It
		// returns before a service that exits immediately has exited.
		File.WriteAllText(composeFilePath, $"""
			services:
				migration:
					image: "{CommonImages.Alpine.FullName}"
					command: ["/bin/sh", "-c", "exit {exitCode}"]
				app:
					image: "{CommonImages.Alpine.FullName}"
					command: ["/bin/sh", "-c", "sleep infinity"]
					depends_on:
						migration:
							condition: service_completed_successfully
			""".Replace("\t", "  ", StringComparison.Ordinal));

		return new ComposeBuilder()
			.WithComposeFile(composeFilePath)
			.Build();
	}

	private static ComposeContainer BuildComposeContainer(int migrationExitCode, int seedingExitCode)
	{
		string composeFileDirectoryPath = Directory.CreateDirectory(Path.Combine(TestSession.TempDirectoryPath, Guid.NewGuid().ToString("D"))).FullName;

		string composeFilePath = Path.Combine(composeFileDirectoryPath, "compose.yml");

		// The app service depends on the completion of both services. Docker Compose
		// starts them at the same time, which lets both of them fail.
		File.WriteAllText(composeFilePath, $"""
			services:
				migration:
					image: "{CommonImages.Alpine.FullName}"
					command: ["/bin/sh", "-c", "exit {migrationExitCode}"]
				seeding:
					image: "{CommonImages.Alpine.FullName}"
					command: ["/bin/sh", "-c", "exit {seedingExitCode}"]
				app:
					image: "{CommonImages.Alpine.FullName}"
					command: ["/bin/sh", "-c", "sleep infinity"]
					depends_on:
						migration:
							condition: service_completed_successfully
						seeding:
							condition: service_completed_successfully
			""".Replace("\t", "  ", StringComparison.Ordinal));

		return new ComposeBuilder()
			.WithComposeFile(composeFilePath)
			.Build();
	}

	[Fact]
	public async Task StartsWhenServiceRanToCompletion()
	{
		// Given
		await using ComposeContainer composeContainer = BuildComposeContainer(0);

		// When
		await composeContainer.StartAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(ContainerStates.Exited, composeContainer.GetServiceContainer("migration").State);
		Assert.Equal(ContainerStates.Running, composeContainer.GetServiceContainer("app").State);
	}

	[Fact]
	public async Task ThrowsWhenServiceExitedUnsuccessfully()
	{
		// Given
		await using ComposeContainer composeContainer = BuildComposeContainer(1);

		// When
		ComposeServiceFailedException exception = await Assert.ThrowsAsync<ComposeServiceFailedException>(() => composeContainer.StartAsync(TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		// Then
		Assert.Contains("'migration-1'", exception.Message, StringComparison.CurrentCulture);
		Assert.Contains("exited with code 1", exception.Message, StringComparison.CurrentCulture);
	}

	[Fact]
	public async Task ThrowsWhenMultipleServicesExitedUnsuccessfully()
	{
		// Given
		await using ComposeContainer composeContainer = BuildComposeContainer(1, 2);

		// When
		ComposeServiceFailedException exception = await Assert.ThrowsAsync<ComposeServiceFailedException>(() => composeContainer.StartAsync(TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		// Then
		Assert.Contains("'migration-1'", exception.Message, StringComparison.CurrentCulture);
		Assert.Contains("'seeding-1'", exception.Message, StringComparison.CurrentCulture);
		Assert.Contains("exited with code 1", exception.Message, StringComparison.CurrentCulture);
		Assert.Contains("exited with code 2", exception.Message, StringComparison.CurrentCulture);
	}
}

public sealed class ComposeContainerRelativeBindMountTest : IAsyncLifetime
{
	private const string FILE_CONTENT = "Docker Compose resolves the bind mount source on the test host.";

	private readonly ComposeContainer _composeContainer;

	public ComposeContainerRelativeBindMountTest()
	{
		RuntimeSkips.IfNoNetworkAliases();

		string composeFileDirectoryPath = Directory.CreateDirectory(Path.Combine(TestSession.TempDirectoryPath, Guid.NewGuid().ToString("D"))).FullName;

		_ = Directory.CreateDirectory(Path.Combine(composeFileDirectoryPath, "data"));
		File.WriteAllText(Path.Combine(composeFileDirectoryPath, "data", "bind-mount.txt"), FILE_CONTENT);

		string composeFilePath = Path.Combine(composeFileDirectoryPath, "compose.yml");

		File.WriteAllText(composeFilePath, $"""
			services:
				app:
					image: "{CommonImages.Alpine.FullName}"
					volumes:
						- "./data:/data"
					command: ["/bin/sh", "-c", "sleep infinity"]
			""".Replace("\t", "  ", StringComparison.Ordinal));

		_composeContainer = new ComposeBuilder()
			.WithComposeFile(composeFilePath)
			.Build();
	}

	public async ValueTask InitializeAsync() => await _composeContainer.StartAsync()
			.ConfigureAwait(false);

	public async ValueTask DisposeAsync() => await _composeContainer.DisposeAsync()
			.ConfigureAwait(false);

	[Fact]
	public async Task ResolvesRelativeBindMountToTestHostPath()
	{
		// Given
		IContainer serviceContainer = _composeContainer.GetServiceContainer("app");

		// When
		byte[] fileContent = await serviceContainer.ReadFileAsync("/data/bind-mount.txt", TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(FILE_CONTENT, Encoding.Default.GetString(fileContent));
	}
}

public sealed class ComposeContainerPathSeparatorTest : IAsyncLifetime
{
	private const string SERVICE_NAME = "app";

	// A colon is a valid character in a Unix path, but it is the default path
	// separator that Docker Compose splits COMPOSE_FILE on. Windows does not allow
	// it in a path, there a Docker Compose file path cannot contain it.
	private static readonly string _directoryNameSuffix = OperatingSystem.IsWindows() ? string.Empty : ":1";

	private readonly ComposeContainer _composeContainer;

	public ComposeContainerPathSeparatorTest()
	{
		RuntimeSkips.IfNoNetworkAliases();

		string composeFileDirectoryPath = Directory.CreateDirectory(Path.Combine(TestSession.TempDirectoryPath, Guid.NewGuid().ToString("D") + _directoryNameSuffix)).FullName;

		string composeFilePath = Path.Combine(composeFileDirectoryPath, "compose.yml");

		File.WriteAllText(composeFilePath, $"""
			services:
				{SERVICE_NAME}:
					image: "{CommonImages.Alpine.FullName}"
					command: ["/bin/sh", "-c", "sleep infinity"]
			""".Replace("\t", "  ", StringComparison.Ordinal));

		_composeContainer = new ComposeBuilder()
			.WithComposeFile(composeFilePath)
			.Build();
	}

	public async ValueTask InitializeAsync() => await _composeContainer.StartAsync()
			.ConfigureAwait(false);

	public async ValueTask DisposeAsync() => await _composeContainer.DisposeAsync()
			.ConfigureAwait(false);

	[Fact]
	public void StartsWhenComposeFilePathContainsPathSeparator()
	{
		// Given
		IContainer serviceContainer = _composeContainer.GetServiceContainer(SERVICE_NAME);

		// When
		ContainerStates state = serviceContainer.State;

		// Then
		Assert.Equal(ContainerStates.Running, state);
	}
}
