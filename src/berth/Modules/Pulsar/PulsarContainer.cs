// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Pulsar;

/// <inheritdoc cref="DockerContainer" />
/// <summary>
/// Initializes a new instance of the <see cref="PulsarContainer" /> class.
/// </summary>
/// <param name="configuration">The container configuration.</param>
[PublicAPI]
public sealed partial class PulsarContainer(PulsarConfiguration configuration) : DockerContainer(configuration)
{
	private readonly PulsarConfiguration _configuration = configuration;

	/// <summary>
	/// Gets the Pulsar broker address.
	/// </summary>
	/// <returns>The Pulsar broker address.</returns>
	public string GetBrokerAddress() => new UriBuilder("pulsar", Hostname, GetMappedPublicPort(PulsarBuilder.PULSAR_BROKER_DATA_PORT)).ToString();

	/// <summary>
	/// Gets the Pulsar web service address.
	/// </summary>
	/// <returns>The Pulsar web service address.</returns>
	public string GetServiceAddress() => new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(PulsarBuilder.PULSAR_WEB_SERVICE_PORT)).ToString();

	/// <summary>
	/// Creates an authentication token.
	/// </summary>
	/// <param name="expiryTime">The time after the authentication token expires.</param>
	/// <param name="ct">Cancellation token.</param>
	/// <returns>A task that completes when the authentication token has been created.</returns>
	/// <exception cref="ArgumentException"></exception>
	public async Task<string> CreateAuthenticationTokenAsync(TimeSpan expiryTime, CancellationToken ct = default)
	{
		if (_configuration.AuthenticationEnabled == false)
		{
			throw new ArgumentException("Failed to create token. Authentication is not enabled.");
		}

		var command = new List<string>
		{
			"bin/pulsar",
			"tokens",
			"create",
			"--secret-key",
			PulsarBuilder.SECRET_KEY_FILE_PATH,
			"--subject",
			PulsarBuilder.USERNAME,
		};

		if (!Timeout.InfiniteTimeSpan.Equals(expiryTime))
		{
			int secondsToMilliseconds;

			if (_configuration.Image.MatchVersion(IsVersionAffectedByGhIssue22811))
			{
				LogExpiryTimeRegression(Logger);
				secondsToMilliseconds = 1000;
			}
			else
			{
				secondsToMilliseconds = 1;
			}

			command.Add("--expiry-time");
			command.Add(string.Create(CultureInfo.InvariantCulture, $"{secondsToMilliseconds * expiryTime.TotalSeconds}s"));
		}

		ExecResult tokensResult = await ExecAsync(command, ct)
			.ConfigureAwait(false);

		if (tokensResult.ExitCode != 0)
		{
			throw new ArgumentException($"Failed to create token. Command returned a non-zero exit code: {tokensResult.Stderr}.");
		}

		return tokensResult.Stdout;
	}

	/// <summary>
	/// Creates the Pulsar startup script.
	/// </summary>
	/// <returns>The Pulsar startup script.</returns>
	internal string CreateStartupScript()
	{
		using var startupScript = new StringWriter();
		startupScript.NewLine = "\n";
		startupScript.WriteLine("#!/bin/bash");

		if (_configuration.AuthenticationEnabled == true)
		{
			startupScript.WriteLine("bin/pulsar tokens create-secret-key --output " + PulsarBuilder.SECRET_KEY_FILE_PATH);
			startupScript.WriteLine("export brokerClientAuthenticationParameters=token:$(bin/pulsar tokens create --secret-key $PULSAR_PREFIX_tokenSecretKey --subject $superUserRoles)");
			startupScript.WriteLine("export CLIENT_PREFIX_authParams=$brokerClientAuthenticationParameters");
			startupScript.WriteLine("bin/apply-config-from-env.py conf/standalone.conf");
			startupScript.WriteLine("bin/apply-config-from-env.py --prefix CLIENT_PREFIX_ conf/client.conf");
		}

		startupScript.Write("bin/pulsar standalone");

		if (_configuration.FunctionsWorkerEnabled == false)
		{
			startupScript.Write(" --no-functions-worker");
			startupScript.Write(" --no-stream-storage");
		}

		return startupScript.ToString();
	}

	private static bool IsVersionAffectedByGhIssue22811(System.Version version) => version.Major == 3 && ((version.Minor == 2 && version.Build is >= 0 and <= 3) || (version.Minor == 3 && version.Build == 0));

	[LoggerMessage(Level = LogLevel.Warning, Message = "The 'apachepulsar/pulsar:3.2.0-3' and '3.3.0' images contains a regression. The expiry time is converted to the wrong unit of time: https://github.com/apache/pulsar/issues/22811.")]
	private static partial void LogExpiryTimeRegression(ILogger logger);
}
