// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Configurations;

/// <summary>
/// Reads and maps the custom configurations from the environment variables.
/// </summary>
internal class EnvironmentConfiguration : CustomConfiguration, ICustomConfiguration
{
	private const string DOCKER_API_VERSION = "DOCKER_API_VERSION";

	private const string DOCKER_CONFIG = "DOCKER_CONFIG";

	private const string DOCKER_HOST = "DOCKER_HOST";

	private const string DOCKER_CONTEXT = "DOCKER_CONTEXT";

	private const string DOCKER_AUTH_CONFIG = "DOCKER_AUTH_CONFIG";

	private const string DOCKER_CERT_PATH = "DOCKER_CERT_PATH";

	private const string DOCKER_TLS = "DOCKER_TLS";

	private const string DOCKER_TLS_VERIFY = "DOCKER_TLS_VERIFY";

	private const string DOCKER_HOST_OVERRIDE = "GB_BERTH_HOST_OVERRIDE";

	private const string DOCKER_SOCKET_OVERRIDE = "GB_BERTH_DOCKER_SOCKET_OVERRIDE";

	private const string CLEANUP_DISABLED = "GB_BERTH_CLEANUP_DISABLED";

	private const string HUB_IMAGE_NAME_PREFIX = "GB_BERTH_HUB_IMAGE_NAME_PREFIX";

	private const string WAIT_STRATEGY_RETRIES = "GB_BERTH_WAIT_STRATEGY_RETRIES";

	private const string WAIT_STRATEGY_INTERVAL = "GB_BERTH_WAIT_STRATEGY_INTERVAL";

	private const string WAIT_STRATEGY_TIMEOUT = "GB_BERTH_WAIT_STRATEGY_TIMEOUT";

	private const string NAMED_PIPE_CONNECTION_TIMEOUT = "GB_BERTH_NAMED_PIPE_CONNECTION_TIMEOUT";

	static EnvironmentConfiguration()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="EnvironmentConfiguration" /> class.
	/// </summary>
	public EnvironmentConfiguration()
		: base(new[]
			{
				DOCKER_API_VERSION,
				DOCKER_CONFIG,
				DOCKER_HOST,
				DOCKER_CONTEXT,
				DOCKER_AUTH_CONFIG,
				DOCKER_CERT_PATH,
				DOCKER_TLS,
				DOCKER_TLS_VERIFY,
				DOCKER_HOST_OVERRIDE,
				DOCKER_SOCKET_OVERRIDE,
				CLEANUP_DISABLED,
				HUB_IMAGE_NAME_PREFIX,
				WAIT_STRATEGY_RETRIES,
				WAIT_STRATEGY_INTERVAL,
				WAIT_STRATEGY_TIMEOUT,
				NAMED_PIPE_CONNECTION_TIMEOUT,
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
		return GetDockerApiVersion(DOCKER_API_VERSION);
	}

	/// <inheritdoc />
	public string? GetDockerConfig()
	{
		return GetDockerConfig(DOCKER_CONFIG);
	}

	/// <inheritdoc />
	public Uri? GetDockerHost()
	{
		return GetDockerHost(DOCKER_HOST);
	}

	/// <inheritdoc />
	public string? GetDockerContext()
	{
		return GetDockerContext(DOCKER_CONTEXT);
	}

	/// <inheritdoc />
	public string? GetDockerHostOverride()
	{
		return GetDockerHostOverride(DOCKER_HOST_OVERRIDE);
	}

	/// <inheritdoc />
	public string? GetDockerSocketOverride()
	{
		return GetDockerSocketOverride(DOCKER_SOCKET_OVERRIDE);
	}

	/// <inheritdoc />
	public JsonDocument? GetDockerAuthConfig()
	{
		return GetDockerAuthConfig(DOCKER_AUTH_CONFIG);
	}

	/// <inheritdoc />
	public string? GetDockerCertPath()
	{
		return GetDockerCertPath(DOCKER_CERT_PATH);
	}

	/// <inheritdoc />
	public bool GetDockerTls()
	{
		return GetDockerTls(DOCKER_TLS);
	}

	/// <inheritdoc />
	public bool GetDockerTlsVerify()
	{
		return GetDockerTlsVerify(DOCKER_TLS_VERIFY);
	}

	/// <inheritdoc />
	public bool GetCleanupDisabled()
	{
		return GetCleanupDisabled(CLEANUP_DISABLED);
	}

	/// <inheritdoc />
	public string? GetHubImageNamePrefix()
	{
		return GetHubImageNamePrefix(HUB_IMAGE_NAME_PREFIX);
	}

	/// <inheritdoc />
	public ushort? GetWaitStrategyRetries()
	{
		return GetWaitStrategyRetries(WAIT_STRATEGY_RETRIES);
	}

	/// <inheritdoc />
	public TimeSpan? GetWaitStrategyInterval()
	{
		return GetWaitStrategyInterval(WAIT_STRATEGY_INTERVAL);
	}

	/// <inheritdoc />
	public TimeSpan? GetWaitStrategyTimeout()
	{
		return GetWaitStrategyTimeout(WAIT_STRATEGY_TIMEOUT);
	}

	/// <inheritdoc />
	public TimeSpan? GetNamedPipeConnectionTimeout()
	{
		return GetWaitStrategyTimeout(NAMED_PIPE_CONNECTION_TIMEOUT);
	}
}
