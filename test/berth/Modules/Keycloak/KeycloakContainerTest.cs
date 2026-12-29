// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

using Keycloak.Net.Models.RealmsAdmin;

namespace GoldBull.Berth.Modules.Keycloak;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
public abstract class KeycloakContainerTest : IAsyncLifetime
{
	private readonly KeycloakContainer _keycloakContainer;

	private readonly string _username;

	private readonly string _password;

	private KeycloakContainerTest(KeycloakContainer keycloakContainer, string username = KeycloakBuilder.DEFAULT_USERNAME, string password = KeycloakBuilder.DEFAULT_PASSWORD)
	{
		_keycloakContainer = keycloakContainer;
		_username = username;
		_password = password;
	}

	public async ValueTask InitializeAsync() => await _keycloakContainer.StartAsync()
			.ConfigureAwait(false);

	public async ValueTask DisposeAsync()
	{
		await DisposeAsyncCore()
			.ConfigureAwait(false);

		GC.SuppressFinalize(this);
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task GetOpenIdEndpointReturnsHttpStatusCodeOk()
	{
		// Given
		using var httpClient = new HttpClient();
		httpClient.BaseAddress = new Uri(_keycloakContainer.GetBaseAddress());

		// When
		using HttpResponseMessage httpResponse = await httpClient.GetAsync(new Uri("/realms/master/.well-known/openid-configuration", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(HttpStatusCode.OK, httpResponse.StatusCode);
		Assert.Equal(_keycloakContainer.GetBaseAddress(), _keycloakContainer.GetConnectionString());
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task MasterRealmIsEnabled()
	{
		// Given
		var keycloakClient = new KeycloakClient(_keycloakContainer.GetBaseAddress(), _username, _password);

		// When
		Realm masterRealm = await keycloakClient.GetRealmAsync("master", TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.True(masterRealm.Enabled);
		AssertStartLoggedNoSecret();
	}

	protected virtual void AssertStartLoggedNoSecret()
	{
	}

	protected virtual ValueTask DisposeAsyncCore() => _keycloakContainer.DisposeAsync();

	[UsedImplicitly]
	public sealed class KeycloakDefaultConfiguration : KeycloakContainerTest
	{
		public KeycloakDefaultConfiguration()
			: base(new KeycloakBuilder(TestSession.GetImageFromDockerfile()).Build())
		{
		}
	}

	// An administrator of its own, with characters that a shell would expand, where the start may have to log in inside the
	// container: before version 26, on an engine that forwards from an address that the server takes for external.
	[UsedImplicitly]
	public sealed class KeycloakV25Configuration : KeycloakContainerTest
	{
		private const string USERNAME = "keeper";

		private const string PASSWORD = "not in $HOME logs";

		private readonly FakeLogger _logger;

		public KeycloakV25Configuration()
			: this(new FakeLogger())
		{
		}

		private KeycloakV25Configuration(FakeLogger logger)
			: base(new KeycloakBuilder(TestSession.GetImageFromDockerfile(stage: "v25_0_6")).WithUsername(USERNAME).WithPassword(PASSWORD).WithLogger(logger).Build(), USERNAME, PASSWORD)
		{
			_logger = logger;
		}

		protected override void AssertStartLoggedNoSecret() =>
			// The library logs the command of every exec.
			Assert.DoesNotContain(_logger.Collector.GetSnapshot(), record => record.Message.Contains(PASSWORD, StringComparison.Ordinal));
	}

	[UsedImplicitly]
	public sealed class KeycloakV26Configuration : KeycloakContainerTest
	{
		public KeycloakV26Configuration()
			: base(new KeycloakBuilder(TestSession.GetImageFromDockerfile(stage: "v26_0_8")).Build())
		{
		}
	}

	[UsedImplicitly]
	public sealed class KeycloakRealmConfiguration : KeycloakContainerTest
	{
		public KeycloakRealmConfiguration()
			: base(new KeycloakBuilder(TestSession.GetImageFromDockerfile()).WithRealm("realm-export.json").Build())
		{
		}

		[Fact]
		[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
		public async Task AllRealmsAreEnabled()
		{
			// Given
			var keycloakClient = new KeycloakClient(_keycloakContainer.GetBaseAddress(), KeycloakBuilder.DEFAULT_USERNAME, KeycloakBuilder.DEFAULT_PASSWORD);

			// When
			IEnumerable<Realm> realms = await keycloakClient.GetRealmsAsync("master", TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			// Then
			Assert.Collection(realms, realm => Assert.True(realm.Enabled), realm => Assert.True(realm.Enabled));
		}

		// An imported realm demands HTTPS from an external address by default, as the master realm does. Where the engine
		// forwards from an address that the server takes for external, the start has to accept the host there too.
		[Fact]
		[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
		public async Task ImportedRealmAcceptsTheHost()
		{
			// Given
			using var httpClient = new HttpClient();
			httpClient.BaseAddress = new Uri(_keycloakContainer.GetBaseAddress());

			// When
			using HttpResponseMessage httpResponse = await httpClient.GetAsync(new Uri("/realms/test-realm/.well-known/openid-configuration", UriKind.Relative), TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			// Then
			Assert.Equal(HttpStatusCode.OK, httpResponse.StatusCode);
		}
	}
}
