// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Transport;

/// <summary>
/// Describes a session protocol to the core: who it is, which port it uses by default, what it needs from a credential domain and what it can carry.
/// </summary>
/// <remarks>
/// <para>
/// A protocol package registers one descriptor next to its <see cref="IDeviceTransportFactory"/> when it selects the protocol for a credential domain
/// (<see cref="NetTillerBuilderExtensions.UseCustomProtocol(INetTillerBuilder, string, TransportDescriptor, IDeviceTransportFactory)"/>). The core reads the descriptor of the active protocol instead of branching on the protocol it
/// knows, so a protocol the library has never heard of is described by data. The descriptor is declarative: it holds no secret, and no member of it reaches into the protocol (a protocol keeps its options, its secrets and its
/// subsystems to itself).
/// </para>
/// <para>
/// <b>Per credential domain.</b> A domain has one session protocol and so one descriptor. The descriptor of a keyed domain is registered under the service key of the domain and is read for that key only, with no fallback to the default
/// domain, as the credentials of the domain are; selecting another protocol replaces the descriptor together with the factory.
/// </para>
/// <para>
/// <b>Identity and matching.</b> <see cref="Key"/> is the identity of the protocol: the protocol key and the name of the transport factory. A platform accepts a protocol by the way it logs in
/// (<see cref="Login"/>, matched against <see cref="PlatformDescriptor.AcceptedLogins"/>), never by the name of the protocol, so a replay or a fake device that logs in as the protocol it stands in for is accepted wherever that
/// protocol is, and a protocol that a package adds is accepted wherever its login style is.
/// </para>
/// <para>
/// <b>Defaults.</b> A member that has no safe default is required, so that the author of a protocol decides it. The capabilities are on by default (<see cref="SupportsFileChannel"/> and
/// <see cref="SupportsShelllessConnection"/>), so that a protocol which cannot serve them is refused by the core with the message that says so instead of failing in the factory; the descriptor is a record, and
/// <see langword="with"/> changes one member of a copy.
/// </para>
/// <para>
/// The members that take a value validate it when they are set: a violation throws an <see cref="ArgumentException"/> whose message is fixed and never repeats the value.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// TransportDescriptor descriptor = new()
/// {
///     Key = "acme-link",
///     RequiresUsername = true,
///     AcceptedSecrets = TransportSecretKinds.Password,
///     Login = TransportLoginStyle.InBandDialog,
///     SupportsFileChannel = false,
/// };
/// </code>
/// </example>
public sealed record TransportDescriptor
{
	private const string DEFAULT_PORT_MESSAGE = "A default port is 1 to 65535.";

	private const string TELEMETRY_NAME_MESSAGE = "A telemetry name is 1 to 32 lower-case ASCII letters, digits or hyphens, starting with a letter; an underscore is not allowed.";

	private const int MIN_PORT = 1;

	private const int MAX_PORT = 65535;

	/// <summary>Gets the key of the protocol.</summary>
	/// <value>
	/// 1 to 32 lower-case ASCII letters, digits or hyphens, starting with a letter; an underscore is not allowed. It names the transport factory that serves the protocol. The package that serves the protocol owns the value and the core knows none. No platform lists it: a platform
	/// accepts the protocol by its <see cref="Login"/>.
	/// </value>
	/// <exception cref="ArgumentNullException">The value is set to <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The value is outside the grammar; the message is fixed and never quotes the value.</exception>
	public required string Key
	{
		get;
		init => field = ProtocolKeys.Require(value, nameof(value));
	}

	/// <summary>Gets the port that a device is reached on when neither the target nor the options of the credential domain name one.</summary>
	/// <value>A port from 1 to 65535, or <see langword="null"/> (the default) for a protocol that has no default port, which then needs a port to be given.</value>
	/// <exception cref="ArgumentOutOfRangeException">The value is set outside 1 to 65535.</exception>
	/// <remarks>
	/// The core holds no port number: the package of a protocol declares the default of its protocol (the constant of its options type, for example <c>SshOptions.DEFAULT_PORT</c>) and lets the host override it by configuration
	/// (<c>DefaultPort</c> of its options), and passes the result to the core in the descriptor. The overload of
	/// <see cref="NetTillerBuilderExtensions.UseCustomProtocol(INetTillerBuilder, string, TransportDescriptor, Func{IServiceProvider, Nullable{Int32}}, Func{IServiceProvider, IDeviceTransportFactory})"/>
	/// that reads the override
	/// from the options of the credential domain sets it, once, when the descriptor is first resolved. The port of a call is the port of the target, then <see cref="NetTillerOptions.Port"/>, then this value, and a call that none of them gives a port is refused. The
	/// <see cref="IDeviceEndpointResolver"/> of the credential domain applies that order for the layers above the client.
	/// </remarks>
	public int? DefaultPort
	{
		get;
		init
		{
			if (value is < MIN_PORT or > MAX_PORT)
			{
				throw new ArgumentOutOfRangeException(nameof(value), DEFAULT_PORT_MESSAGE);
			}

			field = value;
		}
	}

	/// <summary>Gets whether the protocol needs a user name.</summary>
	/// <value><see langword="true"/> when a missing or blank user name is refused before a connection is opened; <see langword="false"/> when the user name is optional or not used.</value>
	public required bool RequiresUsername { get; init; }

	/// <summary>Gets the kinds of secret that the protocol authenticates with.</summary>
	/// <value>
	/// A combination of the kinds. <see cref="TransportSecretKinds.None"/> means that the core makes no statement about the secrets of the protocol, which passes on what is configured and checks what it needs itself; otherwise a secret of at least
	/// one of the kinds must be configured, and a secret of a kind that is not in the set is refused.
	/// </value>
	public required TransportSecretKinds AcceptedSecrets { get; init; }

	/// <summary>Gets where the login of a session takes place.</summary>
	/// <value><see cref="TransportLoginStyle.TransportAuthenticated"/> when the transport authenticates while it connects,
	/// <see cref="TransportLoginStyle.InBandDialog"/> when the login is a dialog in the session.
	/// <see cref="TransportLoginStyle.Unspecified"/> and any number that is not a member of the enumeration are
	/// refused.</value>
	/// <exception cref="ArgumentOutOfRangeException">The value is set to <see cref="TransportLoginStyle.Unspecified"/> or to a number that is not a member of <see cref="TransportLoginStyle"/>.</exception>
	/// <remarks>The core matches this style, and nothing else about the protocol, against the login styles that the platform of a device type accepts (<see cref="PlatformDescriptor.AcceptedLogins"/>): a call is refused with a fixed message when the platform does not accept it.</remarks>
	public required TransportLoginStyle Login
	{
		get;
		init
		{
			if (!Enum.IsDefined(value) || value == TransportLoginStyle.Unspecified)
			{
				throw new ArgumentOutOfRangeException(nameof(value), ProtocolSupport.UNDEFINED_LOGIN_STYLE);
			}

			field = value;
		}
	}

	/// <summary>Gets whether a connection of the protocol can carry a file channel next to its shell.</summary>
	/// <value><see langword="true"/> (the default) when it may; a protocol that cannot sets <see langword="false"/>, and a
	/// file transfer over it is refused before anything is opened. For a protocol that leaves it <see langword="true"/> it
	/// is known only when the connection is open whether a file channel serves it.</value>
	public bool SupportsFileChannel { get; init; } = true;

	/// <summary>Gets whether the protocol can open a connection that carries no shell.</summary>
	/// <value><see langword="true"/> (the default) when it can; a protocol that always carries a shell sets <see langword="false"/>, and a connection without a shell over it is refused before anything is opened.</value>
	public bool SupportsShelllessConnection { get; init; } = true;

	/// <summary>Gets the value of the protocol attribute of the telemetry for sessions of this protocol.</summary>
	/// <value>
	/// A name of the grammar of a protocol key (1 to 32 lower-case ASCII letters, digits or hyphens, starting with a letter), or <see cref="NetTillerTelemetryNames.PROTOCOL_OTHER"/> (the default) when the package declares none. A package that declares a
	/// protocol sets its own key. The grammar bounds the value by length and by characters, and a credential domain has one protocol, so a tag value that came from a package is not an unbounded series.
	/// </value>
	/// <exception cref="ArgumentNullException">The value is set to <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The value is set to something outside the grammar; the message is fixed and never quotes the value.</exception>
	public string TelemetryName
	{
		get;
		init
		{
			ArgumentNullException.ThrowIfNull(value);

			if (!NetTillerTagValues.IsProtocolName(value))
			{
				throw new ArgumentException(TELEMETRY_NAME_MESSAGE, nameof(value));
			}

			field = value;
		}
	} = NetTillerTelemetryNames.PROTOCOL_OTHER;

	/// <summary>Gets whether a configuration read leaves out the checks that need a platform command.</summary>
	/// <value><see langword="true"/> when the read goes straight to the transport, because the checks that look up the configuration command of the platform do not apply to the protocol; <see langword="false"/> (the default) otherwise.</value>
	public bool SkipsConfigPreflight { get; init; }
}
