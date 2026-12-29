// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Configurations;

/// <summary>
/// Reads and maps the custom configurations from the environment variables.
/// </summary>
internal class EnvironmentConfiguration : CustomConfiguration, ICustomConfiguration
{
	private const string DockerApiVersion = "DOCKER_API_VERSION";

	private const string DockerConfig = "DOCKER_CONFIG";

	private const string DockerHost = "DOCKER_HOST";

	private const string DockerContext = "DOCKER_CONTEXT";

	private const string DockerAuthConfig = "DOCKER_AUTH_CONFIG";

	private const string DockerCertPath = "DOCKER_CERT_PATH";

	private const string DockerTls = "DOCKER_TLS";

	private const string DockerTlsVerify = "DOCKER_TLS_VERIFY";

	private const string DockerHostOverride = "GB_BERTH_HOST_OVERRIDE";

	private const string DockerSocketOverride = "GB_BERTH_DOCKER_SOCKET_OVERRIDE";

	private const string CleanupDisabled = "GB_BERTH_CLEANUP_DISABLED";

	private const string HubImageNamePrefix = "GB_BERTH_HUB_IMAGE_NAME_PREFIX";

	private const string WaitStrategyRetries = "GB_BERTH_WAIT_STRATEGY_RETRIES";

	private const string WaitStrategyInterval = "GB_BERTH_WAIT_STRATEGY_INTERVAL";

	private const string WaitStrategyTimeout = "GB_BERTH_WAIT_STRATEGY_TIMEOUT";

	private const string NamedPipeConnectionTimeout = "GB_BERTH_NAMED_PIPE_CONNECTION_TIMEOUT";

	static EnvironmentConfiguration()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="EnvironmentConfiguration" /> class.
	/// </summary>
	public EnvironmentConfiguration()
		: base(new[]
			{
				DockerApiVersion,
				DockerConfig,
				DockerHost,
				DockerContext,
				DockerAuthConfig,
				DockerCertPath,
				DockerTls,
				DockerTlsVerify,
				DockerHostOverride,
				DockerSocketOverride,
				CleanupDisabled,
				HubImageNamePrefix,
				WaitStrategyRetries,
				WaitStrategyInterval,
				WaitStrategyTimeout,
				NamedPipeConnectionTimeout,
			}
			.ToDictionary(key => key, DockerVariables.Read))
	{
	}

	/// <summary>
	/// Gets the <see cref="ICustomConfiguration" /> instance.
	/// </summary>
	public static ICustomConfiguration Instance { get; }
		= new EnvironmentConfiguration();

	/// <inheritdoc />
	public Version? GetDockerApiVersion()
	{
		return GetDockerApiVersion(DockerApiVersion);
	}

	/// <inheritdoc />
	public string? GetDockerConfig()
	{
		return GetDockerConfig(DockerConfig);
	}

	/// <inheritdoc />
	public Uri? GetDockerHost()
	{
		return GetDockerHost(DockerHost);
	}

	/// <inheritdoc />
	public string? GetDockerContext()
	{
		return GetDockerContext(DockerContext);
	}

	/// <inheritdoc />
	public string? GetDockerHostOverride()
	{
		return GetDockerHostOverride(DockerHostOverride);
	}

	/// <inheritdoc />
	public string? GetDockerSocketOverride()
	{
		return GetDockerSocketOverride(DockerSocketOverride);
	}

	/// <inheritdoc />
	public JsonDocument? GetDockerAuthConfig()
	{
		return GetDockerAuthConfig(DockerAuthConfig);
	}

	/// <inheritdoc />
	public string? GetDockerCertPath()
	{
		return GetDockerCertPath(DockerCertPath);
	}

	/// <inheritdoc />
	public bool GetDockerTls()
	{
		return GetDockerTls(DockerTls);
	}

	/// <inheritdoc />
	public bool GetDockerTlsVerify()
	{
		return GetDockerTlsVerify(DockerTlsVerify);
	}

	/// <inheritdoc />
	public bool GetCleanupDisabled()
	{
		return GetCleanupDisabled(CleanupDisabled);
	}

	/// <inheritdoc />
	public string? GetHubImageNamePrefix()
	{
		return GetHubImageNamePrefix(HubImageNamePrefix);
	}

	/// <inheritdoc />
	public ushort? GetWaitStrategyRetries()
	{
		return GetWaitStrategyRetries(WaitStrategyRetries);
	}

	/// <inheritdoc />
	public TimeSpan? GetWaitStrategyInterval()
	{
		return GetWaitStrategyInterval(WaitStrategyInterval);
	}

	/// <inheritdoc />
	public TimeSpan? GetWaitStrategyTimeout()
	{
		return GetWaitStrategyTimeout(WaitStrategyTimeout);
	}

	/// <inheritdoc />
	public TimeSpan? GetNamedPipeConnectionTimeout()
	{
		return GetWaitStrategyTimeout(NamedPipeConnectionTimeout);
	}
}
