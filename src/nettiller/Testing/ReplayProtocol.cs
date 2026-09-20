// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// The description of the replay protocol: the session protocol that answers a session from a recorded one instead of a device.
/// </summary>
/// <remarks>
/// <para>
/// A host selects the protocol for a credential domain with <see cref="TestProtocolBuilderExtensions.UseReplayProtocol"/>, which registers <see cref="Descriptor"/> next to the transport factory of the protocol. The core reads the descriptor and nothing else about the protocol:
/// a driver accepts a session over it when its platform lists the login style of the descriptor (<see cref="PlatformDescriptor.AcceptedLogins"/>), exactly as it accepts a protocol that talks to a real device, so a replay stands in for a device wherever that login style is accepted.
/// </para>
/// <para>
/// The descriptor is declarative and holds no secret. The protocol asks for no user name and makes no statement about secrets, because a replay never authenticates; a host that configures credentials for the domain is not refused for it. The protocol serves the interactive
/// channel only, as the recording of a session holds nothing else: it declares no file channel and no connection without a shell, so the client refuses a file transfer over it before a connection is opened, and the transport factory of the protocol answers a caller that reaches it directly
/// with a request that asks for no shell with the same kind of refusal.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public static class ReplayProtocol
{
	/// <summary>The key of the replay protocol: the key of <see cref="Descriptor"/> and the name of its transport factory.</summary>
	public const string KEY = "replay";

	/// <summary>
	/// The nominal default port of the replay protocol. No socket is opened over the protocol, so the number only gives a call that names no port an endpoint, and it identifies the device in the limits and the logs of the client.
	/// </summary>
	/// <remarks>The port of the target and then <see cref="NetTillerOptions.Port"/> win over this value, as they win over the default port of every protocol.</remarks>
	public const int DEFAULT_PORT = 22;

	/// <summary>Gets the description of the replay protocol that <see cref="TestProtocolBuilderExtensions.UseReplayProtocol"/> registers.</summary>
	/// <value>
	/// A descriptor whose key is <see cref="KEY"/>, whose default port is <see cref="DEFAULT_PORT"/>, that needs no user name and makes no statement about secrets, whose login is done by the transport while it connects
	/// (<see cref="TransportLoginStyle.TransportAuthenticated"/>), that offers neither a file channel nor a connection without a shell, and that is reported to the telemetry as <c>replay</c>. It is shared and immutable; <see langword="with"/> changes one member of a copy.
	/// </value>
	public static TransportDescriptor Descriptor { get; } = new()
	{
		Key = KEY,
		DefaultPort = DEFAULT_PORT,
		RequiresUsername = false,
		AcceptedSecrets = TransportSecretKinds.None,
		Login = TransportLoginStyle.TransportAuthenticated,
		SupportsFileChannel = false,
		SupportsShelllessConnection = false,
		TelemetryName = KEY,
	};
}
