// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// What Core has to know about a protocol of a device to lease, guard and count its connections.
/// </summary>
/// <remarks>The members are not checked when they are set. The registry reports the values that break a rule when the application starts.</remarks>
[Experimental("GBNP0003", Message = "The endpoint model is experimental: it has no protocol package yet and may change in a minor release.")]
public sealed class DeviceEndpointDescriptor
{
	private const int MAX_PORT = 65535;

	private const int MAX_PATTERN_LENGTH = 64;

	/// <summary>Gets the key of the protocol: 1 to 32 lower-case ASCII letters, digits or hyphens, starting with a letter. It is unique in a credential domain.</summary>
	public required string Key { get; init; }

	/// <summary>Gets the port that is used when the call names none, 1 to 65535.</summary>
	public required int DefaultPort { get; init; }

	/// <summary>Gets who opens the connection. The default is <see cref="EndpointCarrier.Own"/>.</summary>
	public EndpointCarrier Carrier { get; init; } = EndpointCarrier.Own;

	/// <summary>Gets the name of the service that the channel provider is asked for. It is required when <see cref="Carrier"/> is <see cref="EndpointCarrier.Channel"/>.</summary>
	public string? CarrierService { get; init; }

	/// <summary>Gets the network transport under the protocol. The default is <see cref="EndpointNetworkTransport.Tcp"/>; a channel carrier cannot use UDP.</summary>
	public EndpointNetworkTransport NetworkTransport { get; init; } = EndpointNetworkTransport.Tcp;

	/// <summary>Gets a value indicating whether the protocol needs a user name.</summary>
	public bool RequiresUsername { get; init; }

	/// <summary>Gets the kinds of secret that the protocol can sign in with.</summary>
	public TransportSecretKinds AcceptedSecrets { get; init; }

	/// <summary>Gets the pool that the leases of the protocol count in: <see langword="null"/> for a pool of its own named <see cref="Key"/>, or <see cref="EndpointLeaseGroups.Session"/> for the pool of the command-line sessions. It has the shape of a key.</summary>
	public string? LeaseGroup { get; init; }

	/// <summary>Gets the number of slots of the pool of the protocol, at least 1. It does not apply to <see cref="EndpointLeaseGroups.Session"/>. The default is 1.</summary>
	public int DefaultCapacity { get; init; } = 1;

	/// <summary>Gets a value indicating whether each operation is guarded as one connection attempt, for a protocol that keeps no connection state.</summary>
	/// <remarks>
	/// <para>
	/// The connection guards are asked about each operation after the policies and the write gate and before its work, as attempt 1 of 1 with the purpose <see cref="ConnectionPurpose.Endpoint"/>, and are told how the work ended.
	/// A connect of such a protocol that succeeds is reported as <see cref="ConnectionAttemptResult.NotAttempted"/>, so it takes no token and clears no count; a connect that fails, and a connection test, are reported as they are.
	/// </para>
	/// <para>There is no separate guard for the operations of a long-lived connection.</para>
	/// </remarks>
	public bool GuardEveryOperation { get; init; }

	/// <summary>Gets a value indicating whether the package of the protocol can detect the device type.</summary>
	public bool SupportsDeviceDetection { get; init; }

	/// <summary>Gets a value indicating whether the package of the protocol redacts its typed payloads.</summary>
	public bool PayloadRedaction { get; init; }

	/// <summary>Gets the value of <c>network.protocol.name</c> in telemetry, with the shape of a key, or <see langword="null"/> to use <see cref="Key"/>.</summary>
	public string? TelemetryName { get; init; }

	/// <summary>Gets the patterns of operation names that a deny list refuses, each 1 to 64 characters. The list is copied, and it is empty by default.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public IReadOnlyList<string> DangerousOperations
	{
		get;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			field = Array.AsReadOnly<string>([.. value]);
		}
	} = [];

	/// <summary>Copies the descriptor with the settings that a host may change.</summary>
	/// <param name="options">The settings of the copy.</param>
	/// <returns>The copy, which has every other member of this descriptor.</returns>
	internal DeviceEndpointDescriptor With(EndpointProtocolOptions options) => new()
	{
		Key = Key,
		DefaultPort = DefaultPort,
		Carrier = Carrier,
		CarrierService = CarrierService,
		NetworkTransport = NetworkTransport,
		RequiresUsername = RequiresUsername,
		AcceptedSecrets = AcceptedSecrets,
		LeaseGroup = options.LeaseGroup,
		DefaultCapacity = options.DefaultCapacity,
		GuardEveryOperation = options.GuardEveryOperation,
		SupportsDeviceDetection = SupportsDeviceDetection,
		PayloadRedaction = PayloadRedaction,
		TelemetryName = TelemetryName,
		DangerousOperations = DangerousOperations,
	};

	/// <summary>Describes the protocol to the capability providers of an endpoint lease, as a transport that has signed in already and has no file channel.</summary>
	/// <returns>The description.</returns>
	internal TransportDescriptor ToTransportDescriptor() => new()
	{
		Key = Key,
		DefaultPort = DefaultPort,
		RequiresUsername = RequiresUsername,
		AcceptedSecrets = AcceptedSecrets,
		Login = TransportLoginStyle.TransportAuthenticated,
		SupportsFileChannel = false,
		TelemetryName = EffectiveTelemetryName,
	};

	/// <summary>Gets the telemetry name that is used.</summary>
	internal string EffectiveTelemetryName => TelemetryName ?? Key;

	/// <summary>Lists what breaks a rule of the members. Each text begins with the name of the member and quotes no value.</summary>
	/// <returns>The problems, empty when the descriptor is usable.</returns>
	internal IReadOnlyList<string> Problems()
	{
		List<string> problems = [];
		if (!ProtocolKeys.IsValid(Key))
		{
			problems.Add($"{nameof(Key)} is not 1 to 32 lower-case ASCII letters, digits or hyphens that start with a letter.");
		}

		if (DefaultPort is < 1 or > MAX_PORT)
		{
			problems.Add($"{nameof(DefaultPort)} is not 1 to 65535.");
		}

		if (DefaultCapacity < 1)
		{
			problems.Add($"{nameof(DefaultCapacity)} is not positive.");
		}

		if (!Enum.IsDefined(Carrier))
		{
			problems.Add($"{nameof(Carrier)} is not a defined value.");
		}

		if (Carrier == EndpointCarrier.Channel && string.IsNullOrWhiteSpace(CarrierService))
		{
			problems.Add($"{nameof(CarrierService)} is required for a channel carrier.");
		}

		if (!Enum.IsDefined(NetworkTransport))
		{
			problems.Add($"{nameof(NetworkTransport)} is not a defined value.");
		}
		else if (Carrier == EndpointCarrier.Channel && NetworkTransport == EndpointNetworkTransport.Udp)
		{
			problems.Add($"{nameof(NetworkTransport)} cannot be UDP for a channel carrier.");
		}

		// The group is part of the lease key, so it has the shape of a key, which cannot hold the separator of the key.
		if (LeaseGroup is not null && !ProtocolKeys.IsValid(LeaseGroup))
		{
			problems.Add($"{nameof(LeaseGroup)} is not 1 to 32 lower-case ASCII letters, digits or hyphens that start with a letter.");
		}

		if (TelemetryName is not null && !NetTillerTagValues.IsProtocolName(TelemetryName))
		{
			problems.Add($"{nameof(TelemetryName)} is not 1 to 32 lower-case ASCII letters, digits or hyphens that start with a letter.");
		}

		if (DangerousOperations.Any(static pattern => string.IsNullOrWhiteSpace(pattern) || pattern.Length > MAX_PATTERN_LENGTH))
		{
			problems.Add($"{nameof(DangerousOperations)} holds a pattern that is blank or longer than 64 characters.");
		}

		return problems;
	}
}
