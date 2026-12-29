// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Pulsar;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class PulsarBuilder : ContainerBuilder<PulsarBuilder, PulsarContainer, PulsarConfiguration>
{
	/// <summary>
	/// The port of the binary protocol in the container.
	/// </summary>
	public const ushort PULSAR_BROKER_DATA_PORT = 6650;

	/// <summary>
	/// The port of the admin API in the container.
	/// </summary>
	public const ushort PULSAR_WEB_SERVICE_PORT = 8080;

	/// <summary>
	/// The path of the startup script in the container.
	/// </summary>
	public const string STARTUP_SCRIPT_FILE_PATH = "/gb-berth.sh";

	/// <summary>
	/// The path of the key that signs authentication tokens in the container.
	/// </summary>
	public const string SECRET_KEY_FILE_PATH = "/tmp/secret.key";

	/// <summary>
	/// The super user that authentication tokens are created for.
	/// </summary>
	public const string USERNAME = "test-user";

	private static readonly IReadOnlyDictionary<string, string> AuthenticationEnvVars = InitAuthenticationEnvVars();

	/// <summary>
	/// Initializes a new instance of the <see cref="PulsarBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>apachepulsar/pulsar:3.0.9@sha256:480856a9ab7cf72936cebd3fa21489647b94a4a8204e1706c632a36047e97b8b</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/apachepulsar/pulsar/tags" />.
	/// <include file="PulsarBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public PulsarBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="PulsarBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/apachepulsar/pulsar/tags" />.
	/// <include file="PulsarBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public PulsarBuilder(IImage image)
		: this(new PulsarConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="PulsarBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private PulsarBuilder(PulsarConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override PulsarConfiguration DockerResourceConfiguration { get; }

	/// <summary>
	/// Enables authentication.
	/// </summary>
	/// <remarks>
	/// To create an authentication call <see cref="PulsarContainer.CreateAuthenticationTokenAsync" />.
	/// </remarks>
	/// <returns>A configured instance of <see cref="Pulsar" />.</returns>
	public PulsarBuilder WithAuthentication()
	{
		return Merge(DockerResourceConfiguration, new PulsarConfiguration(authenticationEnabled: true))
			.WithEnvironment(AuthenticationEnvVars);
	}

	/// <summary>
	/// Enables function workers.
	/// </summary>
	/// <param name="functionsWorkerEnabled">Determines whether function workers is enabled or not.</param>
	/// <returns>A configured instance of <see cref="Pulsar" />.</returns>
	public PulsarBuilder WithFunctionsWorker(bool functionsWorkerEnabled = true)
	{
		return Merge(DockerResourceConfiguration, new PulsarConfiguration(functionsWorkerEnabled: functionsWorkerEnabled));
	}

	/// <inheritdoc />
	public override PulsarContainer Build()
	{
		Validate();

		var waitStrategy = Wait.ForUnixContainer();

		if (DockerResourceConfiguration.AuthenticationEnabled.GetValueOrDefault())
		{
			waitStrategy = waitStrategy.UntilFileExists(SECRET_KEY_FILE_PATH, FileSystem.Container);
		}

		if (DockerResourceConfiguration.FunctionsWorkerEnabled.GetValueOrDefault())
		{
			waitStrategy = waitStrategy.UntilMessageIsLogged("Function worker service started");
		}

		waitStrategy = waitStrategy.AddCustomWaitStrategy(new WaitUntil(DockerResourceConfiguration.AuthenticationEnabled.GetValueOrDefault()));

		var pulsarBuilder = DockerResourceConfiguration.WaitStrategies.Count() > 1 ? this : WithWaitStrategy(waitStrategy);
		return new PulsarContainer(pulsarBuilder.DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override PulsarBuilder Init()
	{
		return base.Init()
			.WithPortBinding(PULSAR_BROKER_DATA_PORT, true)
			.WithPortBinding(PULSAR_WEB_SERVICE_PORT, true)
			.WithFunctionsWorker(false)
			.WithConnectionStringProvider(() => new PulsarConnectionStringProvider())
			.WithStartupScript(container => container.CreateStartupScript());
	}

	/// <inheritdoc />
	protected override PulsarBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new PulsarConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override PulsarBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new PulsarConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override PulsarBuilder Merge(PulsarConfiguration oldValue, PulsarConfiguration newValue)
	{
		return new PulsarBuilder(new PulsarConfiguration(oldValue, newValue));
	}

	private static ReadOnlyDictionary<string, string> InitAuthenticationEnvVars()
	{
		const string authenticationPlugin = "org.apache.pulsar.client.impl.auth.AuthenticationToken";
		var authenticationEnvVars = new Dictionary<string, string>();
		authenticationEnvVars.Add("authenticateOriginalAuthData", "false");
		authenticationEnvVars.Add("authenticationEnabled", "true");
		authenticationEnvVars.Add("authorizationEnabled", "true");
		authenticationEnvVars.Add("authenticationProviders", "org.apache.pulsar.broker.authentication.AuthenticationProviderToken");
		authenticationEnvVars.Add("brokerClientAuthenticationPlugin", authenticationPlugin);
		authenticationEnvVars.Add("CLIENT_PREFIX_authPlugin", authenticationPlugin);
		authenticationEnvVars.Add("PULSAR_PREFIX_authenticationRefreshCheckSeconds", "5");
		authenticationEnvVars.Add("PULSAR_PREFIX_tokenSecretKey", "file://" + SECRET_KEY_FILE_PATH);
		authenticationEnvVars.Add("superUserRoles", USERNAME);
		return new ReadOnlyDictionary<string, string>(authenticationEnvVars);
	}

	/// <summary>
	/// Waits until the HTTP request <c>GET /admin/v2/namespaces/public/default</c>
	/// is completed successfully.
	/// </summary>
	private sealed class WaitUntil : IWaitUntil
	{
		private readonly HttpWaitStrategy _httpWaitStrategy = new HttpWaitStrategy()
			.ForPath("/admin/v2/namespaces/public/default")
			.ForPort(PULSAR_WEB_SERVICE_PORT);

		private readonly bool _authenticationEnabled;

		private string? _authToken;

		/// <summary>
		/// Initializes a new instance of the <see cref="WaitUntil" /> class.
		/// </summary>
		/// <param name="authenticationEnabled">A value indicating whether authentication is enabled or not.</param>
		public WaitUntil(bool authenticationEnabled)
		{
			_authenticationEnabled = authenticationEnabled;
		}

		/// <inheritdoc />
		public Task<bool> UntilAsync(IContainer container)
		{
			// The builder gives this strategy to Pulsar containers only.
			return UntilAsync((container as PulsarContainer)!);
		}

		/// <inheritdoc cref="IWaitUntil.UntilAsync" />
		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The token command fails until the broker has written its key, so the wait tries again.")]
		private async Task<bool> UntilAsync(PulsarContainer container)
		{
			if (_authenticationEnabled && _authToken == null)
			{
				try
				{
					_authToken = await container.CreateAuthenticationTokenAsync(TimeSpan.FromHours(1))
						.ConfigureAwait(false);

					_ = _httpWaitStrategy.WithHeader("Authorization", "Bearer " + _authToken.Trim());
				}
				catch
				{
					return false;
				}
			}

			return await _httpWaitStrategy.UntilAsync(container)
				.ConfigureAwait(false);
		}
	}
}
