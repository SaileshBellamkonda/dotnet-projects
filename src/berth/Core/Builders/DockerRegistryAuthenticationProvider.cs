// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Builders;

/// <inheritdoc cref="IDockerRegistryAuthenticationProvider" />
/// <remarks>
/// Initializes a new instance of the <see cref="DockerRegistryAuthenticationProvider" /> class.
/// </remarks>
/// <param name="dockerConfig">The Docker config.</param>
/// <param name="logger">The logger.</param>
[method: PublicAPI]
internal sealed class DockerRegistryAuthenticationProvider(DockerConfig dockerConfig, ILogger logger) : IDockerRegistryAuthenticationProvider
{
	private const string DOCKER_HUB = "https://index.docker.io/v1/";

	private static readonly ConcurrentDictionary<string, Lazy<IDockerRegistryAuthenticationConfiguration>> _credentials = new();

	private readonly DockerConfig _dockerConfig = dockerConfig;

	private readonly ILogger _logger = logger;

	/// <summary>
	/// Initializes a new instance of the <see cref="DockerRegistryAuthenticationProvider" /> class.
	/// </summary>
	/// <param name="logger">The logger.</param>
	[PublicAPI]
	public DockerRegistryAuthenticationProvider(ILogger logger)
		: this(DockerConfig.Instance, logger)
	{
	}

	/// <inheritdoc />
	public bool IsApplicable(string hostname) => true;

	/// <inheritdoc />
	public IDockerRegistryAuthenticationConfiguration GetAuthConfig(string? hostname)
	{
		Lazy<IDockerRegistryAuthenticationConfiguration> lazyAuthConfig = _credentials.GetOrAdd(hostname ?? DOCKER_HUB, key => new Lazy<IDockerRegistryAuthenticationConfiguration>(() => GetUncachedAuthConfig(key)));
		return lazyAuthConfig.Value;
	}

	private static JsonDocument GetDefaultDockerAuthConfig() => EnvironmentConfiguration.Instance.GetDockerAuthConfig() ?? PropertiesFileConfiguration.Instance.GetDockerAuthConfig() ?? JsonDocument.Parse("{}");

	private IDockerRegistryAuthenticationConfiguration GetUncachedAuthConfig(string hostname)
	{
		using JsonDocument dockerAuthConfigJsonDocument = GetDefaultDockerAuthConfig();
		IDockerRegistryAuthenticationConfiguration? authConfig;

		if (_dockerConfig.Exists)
		{
			using JsonDocument dockerConfigJsonDocument = _dockerConfig.Parse();
			authConfig = new IDockerRegistryAuthenticationProvider[]
				{
							new CredsHelperProvider(dockerConfigJsonDocument, _logger),
							new CredsStoreProvider(dockerConfigJsonDocument, _logger),
							new Base64Provider(dockerConfigJsonDocument, _logger),
							new Base64Provider(dockerAuthConfigJsonDocument, _logger),
				}
				.Select(authenticationProvider => authenticationProvider.GetAuthConfig(hostname))
				.FirstOrDefault(authenticationProvider => authenticationProvider != null);
		}
		else
		{
			_logger.DockerConfigFileNotFound(_dockerConfig.FullName);
			Base64Provider authConfigProvider = new(dockerAuthConfigJsonDocument, _logger);
			authConfig = authConfigProvider.GetAuthConfig(hostname);
		}

		if (authConfig != null)
		{
			return authConfig;
		}

		_logger.DockerRegistryCredentialNotFound(hostname);
		return default(DockerRegistryAuthenticationConfiguration);
	}
}
