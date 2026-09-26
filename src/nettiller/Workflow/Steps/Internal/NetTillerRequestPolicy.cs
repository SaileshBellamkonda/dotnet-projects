// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps.Internal;

/// <summary>
/// Turns a request's connection override into the <see cref="DeviceTarget"/> an operation runs against, enforcing the
/// worker's override policy.
/// </summary>
/// <remarks>
/// <para>
/// The policy never copies request data into <see cref="DeviceCredentials"/>: the returned target's
/// <see cref="DeviceTarget.Credentials"/> is always <see langword="null"/>, so credentials come exclusively from the
/// worker's <see cref="NetTillerOptions"/> (or a registered credential provider).
/// </para>
/// <para>
/// A request value that equals what the credential domain already configures is not an override, and "equals" is decided on the values Core resolves, not on the raw
/// request: the host (compared without regard to case), the device type (compared without regard to case, the way the registry looks it up), and the port, which is
/// compared with the port the call would actually use, which the <see cref="IDeviceEndpointResolver"/> of the credential domain answers (the configured <see cref="NetTillerOptions.Port"/>, else the default port of the session protocol of
/// the credential domain). The policy holds no port number: a domain whose protocol has no default port, or that selected none, leaves an unset port with nothing to match, so any port a request names is an override.
/// An unset port therefore still matches a request that names the default explicitly, whatever the device type is.
/// Workflows always name the host, port, and device type of their target, so this is what lets
/// <see cref="NetTillerStepOptions.AllowRequestConnectionOverride"/> be <see langword="false"/> for a domain that configures a single device.
/// A value that equals the configuration is resolved to the configured value (or left to Core), so it can never address the device
/// under a different spelling.
/// </para>
/// </remarks>
internal static class NetTillerRequestPolicy
{
	// The configured target: it names no host, port or device type, so the options of the credential domain supply every value the resolver needs.
	private static readonly DeviceTarget _configuredTarget = new(string.Empty);

	/// <summary>
	/// Resolves the target for a request.
	/// </summary>
	/// <param name="connection">The request's optional connection override.</param>
	/// <param name="options">The step options that decide whether overrides are honored.</param>
	/// <param name="coreOptions">The Core options that supply the configured host.</param>
	/// <param name="endpoints">The endpoint resolver of the credential domain, which says the port Core will use for the configured target, or <see langword="null"/> when there is none (no port is then known, and any port a request names is an override).</param>
	/// <returns>A credential-free <see cref="DeviceTarget"/>. Its port and device type are <see langword="null"/> when the request did not override them (or named the configured value), so Core applies its configured defaults.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> or <paramref name="coreOptions"/> is <see langword="null"/>.</exception>
	/// <exception cref="StepFailureException">
	/// Thrown with the <c>Unsupported</c> error code when overrides are disabled and the request names a host, port, or device type that
	/// differs from the configured one (the message says which, and that no host is configured when that is the case); when the override
	/// is malformed; or when no host is configured and the request supplies none. A request over Telnet is not refused here: the Telnet transport
	/// refuses the connection unless <c>TelnetOptions.Allow</c> is set (<c>UseTelnetProtocol</c>), and the step reports that refusal with the same <c>Unsupported</c> code.
	/// </exception>
	public static DeviceTarget ResolveTarget(DeviceConnectionOverrideV2? connection, NetTillerStepOptions options, NetTillerOptions coreOptions, IDeviceEndpointResolver? endpoints)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(coreOptions);

		string? configuredHost = string.IsNullOrWhiteSpace(coreOptions.Host) ? null : coreOptions.Host.Trim();
		string? configuredDeviceType = string.IsNullOrWhiteSpace(coreOptions.DeviceType) ? null : coreOptions.DeviceType.Trim();

		bool hostDiffers = connection?.Host is { } requestedHost && !string.Equals(requestedHost, configuredHost, StringComparison.OrdinalIgnoreCase);
		bool deviceTypeDiffers = connection?.DeviceType is { } requestedDeviceType && !string.Equals(requestedDeviceType, configuredDeviceType, StringComparison.OrdinalIgnoreCase);

		// The Enter sequence differs when it is not the one the configuration already gives the device type of the call; a text that is not valid differs too, and is refused below by the validation of the contract.
		bool enterSequenceDiffers = connection?.EnterSequence is { } requestedEnter
			&& !(EnterSequenceText.TryParse(requestedEnter, out string? requestedCharacters, out _) && string.Equals(requestedCharacters, ConfiguredEnterSequenceOf(coreOptions, connection.DeviceType ?? configuredDeviceType), StringComparison.Ordinal));

		// Compared against the port Core would actually resolve to (the default port of the session protocol of the credential domain when NetTillerOptions.Port is unset), not the raw nullable option:
		// otherwise every request that names a port - which workflows always do - would look like an override. A port that Core does not resolve gives the request nothing to match.
		// A call with no host at all (none configured, none requested) is refused for that below, whatever port it names, and the endpoint of a call is not resolved without a host: the port is not compared then,
		// so the refusal says that no host is configured and not that the port differs.
		bool hostless = configuredHost is null && connection?.Host is null;
		bool portDiffers = !hostless && connection?.Port is { } requestedPort && requestedPort != ConfiguredPortOf(endpoints);

		if ((hostDiffers || portDiffers || deviceTypeDiffers || enterSequenceDiffers) && !options.AllowRequestConnectionOverride)
		{
			throw NetTillerFailure.Create(DeviceErrorCodes.UNSUPPORTED, DisabledMessage(configuredHost, hostDiffers, portDiffers, deviceTypeDiffers, enterSequenceDiffers));
		}

		// The shape of the override (the validation of the contract), after the policy: a request that was refused for naming another device is not told how to spell it.
		NetTillerRequestValidation.RequireConnection(connection);

		// Only a value that differs from the configuration reaches the target; the rest is left to Core's configured defaults.
		string? host = hostDiffers ? connection!.Host : configuredHost;
		if (string.IsNullOrWhiteSpace(host))
		{
			throw NetTillerFailure.Create(
				DeviceErrorCodes.UNSUPPORTED,
				options.AllowRequestConnectionOverride
					? "No device host is configured and the request did not supply one."
					: "No device host is configured (NetTillerOptions.Host is not set) and per-request connection overrides are disabled (AllowRequestConnectionOverride is false), so no host can be resolved.");
		}

		return new(host, portDiffers ? connection!.Port : null, deviceTypeDiffers ? connection!.DeviceType : null)
		{
			EnterSequence = enterSequenceDiffers ? EnterSequenceText.Parse(connection!.EnterSequence, nameof(connection)) : null,
		};
	}

	// What the configuration gives the device type: the entry of the map of the credential domain, else its setting, as characters; null when it sets none.
	private static string? ConfiguredEnterSequenceOf(NetTillerOptions coreOptions, string? deviceType)
	{
		string? text = deviceType is not null && coreOptions.EnterSequences.TryGetValue(deviceType.Trim(), out string? mapped) ? mapped : coreOptions.EnterSequence;
		return text is not null && EnterSequenceText.TryParse(text, out string? characters, out _) ? characters : null;
	}

	private static int? ConfiguredPortOf(IDeviceEndpointResolver? endpoints) =>
		endpoints is not null && endpoints.TryResolve(_configuredTarget, out DeviceEndpoint? endpoint) ? endpoint.Port : null;

	private static string DisabledMessage(string? configuredHost, bool hostDiffers, bool portDiffers, bool deviceTypeDiffers, bool enterSequenceDiffers)
	{
		// Values are never quoted: the message says what differs, not what was asked for.
		if (hostDiffers && configuredHost is null)
		{
			return "Per-request connection overrides are disabled (AllowRequestConnectionOverride is false) and no device host is configured (NetTillerOptions.Host is not set), so the request cannot name a host. Configure NetTillerOptions.Host for the credential domain or allow overrides.";
		}

		List<string> differing = [];
		if (hostDiffers)
		{
			differing.Add("host");
		}

		if (portDiffers)
		{
			differing.Add("port");
		}

		if (deviceTypeDiffers)
		{
			differing.Add("device type");
		}

		if (enterSequenceDiffers)
		{
			differing.Add("Enter sequence");
		}

		string list = differing.Count switch
		{
			1 => differing[0],
			2 => $"{differing[0]} and {differing[1]}",
			_ => $"{string.Join(", ", differing[..^1])}, and {differing[^1]}",
		};
		return $"Per-request connection overrides are disabled (AllowRequestConnectionOverride is false), and the request names a different {list} than the configured target.";
	}
}
