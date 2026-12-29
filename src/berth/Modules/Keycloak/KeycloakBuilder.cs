// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Keycloak;

/// <inheritdoc />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class KeycloakBuilder : ContainerBuilder<KeycloakBuilder, KeycloakContainer, KeycloakConfiguration>
{
	/// <summary>
	/// The port of the web interface and the API in the container.
	/// </summary>
	public const ushort KEYCLOAK_PORT = 8080;

	/// <summary>
	/// The port of the health endpoint from Keycloak 25 on.
	/// </summary>
	public const ushort KEYCLOAK_HEALTH_PORT = 9000;

	/// <summary>
	/// The default name of the administrator.
	/// </summary>
	public const string DEFAULT_USERNAME = "admin";

	/// <summary>
	/// The default password of the administrator.
	/// </summary>
	public const string DEFAULT_PASSWORD = "admin";

	/// <summary>
	/// Initializes a new instance of the <see cref="KeycloakBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>quay.io/keycloak/keycloak:21.1@sha256:3408c186dde4a95c2b99ef1290721bf1d253d64ba3a1de0a46c667b8288051f0</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://quay.io/repository/keycloak/keycloak?tab=tags" />.
	/// <include file="KeycloakBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public KeycloakBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="KeycloakBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://quay.io/repository/keycloak/keycloak?tab=tags" />.
	/// <include file="KeycloakBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public KeycloakBuilder(IImage image)
		: this(new KeycloakConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="KeycloakBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private KeycloakBuilder(KeycloakConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override KeycloakConfiguration DockerResourceConfiguration { get; }

	/// <summary>
	/// Sets the Keycloak admin username.
	/// </summary>
	/// <remarks>
	/// <include file="KeycloakBuilder.Generated.xml" path="doc/member[@name='WithUsername(System.String)']/*" />
	/// </remarks>
	/// <param name="username">The Keycloak admin username.</param>
	/// <returns>A configured instance of <see cref="KeycloakBuilder" />.</returns>
	public KeycloakBuilder WithUsername(string username)
	{
		return Merge(DockerResourceConfiguration, new KeycloakConfiguration(username: username))
			.WithEnvironment("KC_BOOTSTRAP_ADMIN_USERNAME", username)
			.WithEnvironment("KEYCLOAK_ADMIN", username);
	}

	/// <summary>
	/// Sets the Keycloak admin password.
	/// </summary>
	/// <remarks>
	/// <include file="KeycloakBuilder.Generated.xml" path="doc/member[@name='WithPassword(System.String)']/*" />
	/// </remarks>
	/// <param name="password">The Keycloak admin password.</param>
	/// <returns>A configured instance of <see cref="KeycloakBuilder" />.</returns>
	public KeycloakBuilder WithPassword(string password)
	{
		return Merge(DockerResourceConfiguration, new KeycloakConfiguration(password: password))
			.WithEnvironment("KC_BOOTSTRAP_ADMIN_PASSWORD", password)
			.WithEnvironment("KEYCLOAK_ADMIN_PASSWORD", password);
	}

	/// <summary>
	/// Configures Keycloak to import a realm configuration file during startup.
	/// </summary>
	/// <remarks>
	/// The file will be copied to the <c>/opt/keycloak/data/import/</c> directory
	/// inside the container:
	/// https://www.keycloak.org/server/importExport#_importing_a_realm_during_startup.
	/// </remarks>
	/// <param name="realmConfigurationFilePath">The local path to the realm configuration file (JSON).</param>
	/// <returns>A configured instance of <see cref="KeycloakBuilder" />.</returns>
	public KeycloakBuilder WithRealm(string realmConfigurationFilePath)
	{
		DirectoryPath target = DirectoryPath.Of("/opt/keycloak/data/import/");
		KeycloakBuilder builder = WithCommand("--import-realm");

		if (Uri.TryCreate(realmConfigurationFilePath, UriKind.Absolute, out Uri? uri)
			&& Uri.IsWellFormedUriString(realmConfigurationFilePath, UriKind.Absolute)
			&& (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeFile))
		{
			return builder.WithResourceMapping(uri, target);
		}

		return File.GetAttributes(realmConfigurationFilePath).HasFlag(FileAttributes.Directory)
			? builder.WithResourceMapping(DirectoryPath.Of(realmConfigurationFilePath), target)
			: builder.WithResourceMapping(FilePath.Of(realmConfigurationFilePath), target);
	}

	/// <inheritdoc />
	/// <remarks>
	/// <para>
	/// The container is ready when the administrator exists, the health endpoint answers and the server accepts the host.
	/// </para>
	/// <para>
	/// A realm with <c>sslRequired=external</c>, the default, demands HTTPS from an address that Keycloak does not take
	/// for local. Before Keycloak 26 a link-local address is not local, and an engine can forward a published port from
	/// one. Where the server refuses the host for that reason, each such realm is set to <c>sslRequired=none</c> with the
	/// administration CLI inside the container, so that the host is served as it is where the engine forwards from a
	/// private address. A realm that demands HTTPS from every address is not changed. Custom wait strategies replace this
	/// step.
	/// </para>
	/// </remarks>
	public override KeycloakContainer Build()
	{
		Validate();

		Predicate<System.Version> predicate = v => v.Major >= 25;

		var image = DockerResourceConfiguration.Image;

		// https://www.keycloak.org/docs/latest/release_notes/index.html#management-port-for-metrics-and-health-endpoints.
		var isMajorVersionGreaterOrEqual25 = image.MatchLatestOrNightly() || image.MatchVersion(predicate);

		var waitStrategy = Wait.ForUnixContainer()
			.UntilMessageIsLogged("Added user '[^']+' to realm '[^']+'|Created temporary admin user with username \\S+")
			.UntilHttpRequestIsSucceeded(request =>
				request.ForPath("/health/ready").ForPort(isMajorVersionGreaterOrEqual25 ? KEYCLOAK_HEALTH_PORT : KEYCLOAK_PORT))
			.AddCustomWaitStrategy(new WaitUntil());

		var keycloakBuilder = DockerResourceConfiguration.WaitStrategies.Count() > 1 ? this : WithWaitStrategy(waitStrategy);
		return new KeycloakContainer(keycloakBuilder.DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override KeycloakBuilder Init()
	{
		return base.Init()
			.WithCommand("start-dev")
			.WithPortBinding(KEYCLOAK_PORT, true)
			.WithPortBinding(KEYCLOAK_HEALTH_PORT, true)
			.WithUsername(DEFAULT_USERNAME)
			.WithPassword(DEFAULT_PASSWORD)
			.WithEnvironment("KC_HEALTH_ENABLED", "true")
			.WithConnectionStringProvider(() => new KeycloakConnectionStringProvider());
	}

	/// <inheritdoc />
	protected override void Validate()
	{
		base.Validate();

		_ = Guard.Argument(DockerResourceConfiguration.Username, nameof(DockerResourceConfiguration.Username))
			.NotNull()
			.NotEmpty();

		_ = Guard.Argument(DockerResourceConfiguration.Password, nameof(DockerResourceConfiguration.Password))
			.NotNull()
			.NotEmpty();
	}

	/// <inheritdoc />
	protected override KeycloakBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new KeycloakConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override KeycloakBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new KeycloakConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override KeycloakBuilder Merge(KeycloakConfiguration oldValue, KeycloakConfiguration newValue)
	{
		return new KeycloakBuilder(new KeycloakConfiguration(oldValue, newValue));
	}

	/// <summary>
	/// Waits until the server accepts the host, and lets it in where it demands HTTPS from the host's address.
	/// </summary>
	private sealed class WaitUntil : IWaitUntil
	{
		private const string ADMIN_CLI = "/opt/keycloak/bin/kcadm.sh";

		private const string ADMIN_CLI_CONFIGURATION = "/tmp/kcadm.config";

		// The library logs the command of every exec, so the command names the variables that hold the administrator, which
		// the builder sets for every version, and the shell in the container reads them. The CLI reaches the server over
		// the loopback address of the container, which never needs HTTPS.
		private static readonly string[] LogIn =
		[
			"/bin/sh",
			"-c",
			ADMIN_CLI + " config credentials --config " + ADMIN_CLI_CONFIGURATION + " --server http://localhost:" + KEYCLOAK_PORT.ToString(CultureInfo.InvariantCulture)
				+ " --realm master --user \"$KEYCLOAK_ADMIN\" --password \"$KEYCLOAK_ADMIN_PASSWORD\"",
		];

		/// <inheritdoc />
		public async Task<bool> UntilAsync(IContainer container)
		{
			HttpStatusCode? status = null;

			var request = new HttpWaitStrategy()
				.ForPath("/realms/master/.well-known/openid-configuration")
				.ForPort(KEYCLOAK_PORT)
				.ForStatusCodeMatching(statusCode =>
				{
					status = statusCode;
					return true;
				});

			if (!await request.UntilAsync(container)
				.ConfigureAwait(false))
			{
				return false;
			}

			if (status == HttpStatusCode.Forbidden)
			{
				await AcceptHostAsync(container)
					.ConfigureAwait(false);
			}

			return true;
		}

		private static async Task AcceptHostAsync(IContainer container)
		{
			_ = await container.ExecAsync(LogIn)
				.ThrowOnFailure()
				.ConfigureAwait(false);

			var listing = await RunAsync(container, "get", "realms", "--fields", "realm,sslRequired")
				.ConfigureAwait(false);

			using var realms = JsonDocument.Parse(listing.Stdout);

			foreach (var realm in realms.RootElement.EnumerateArray())
			{
				if (!"external".Equals(realm.GetProperty("sslRequired").GetString(), StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}

				_ = await RunAsync(container, "update", "realms/" + Uri.EscapeDataString(realm.GetProperty("realm").GetString()!), "-s", "sslRequired=NONE")
					.ConfigureAwait(false);
			}
		}

		private static Task<ExecResult> RunAsync(IContainer container, params string[] arguments)
		{
			return container.ExecAsync([ADMIN_CLI, .. arguments, "--config", ADMIN_CLI_CONFIGURATION])
				.ThrowOnFailure();
		}
	}
}
