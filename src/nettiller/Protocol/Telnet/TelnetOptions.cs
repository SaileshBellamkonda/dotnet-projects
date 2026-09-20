// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// The settings of the Telnet transport.
/// </summary>
/// <remarks>
/// <para>
/// Telnet sends the login and every command in clear text and cannot verify the device it talks to, so it is off until it is switched on: registering the transport
/// (<see cref="NetTillerTelnetBuilderExtensions.UseTelnetProtocol(INetTillerBuilder, Action{TelnetOptions}?)"/>) does not enable it, and a connection attempt while <see cref="Allow"/> is
/// <see langword="false"/> is refused with a <see cref="DeviceUnsupportedException"/> before any socket is opened. Turn it on only for devices that offer nothing else, on a network
/// segment that is trusted for it.
/// </para>
/// <para>The options bind from configuration under <c>NetTiller:Telnet</c>; a credential domain (a keyed <see cref="INetTillerBuilder"/>) has options of its own.</para>
/// <para>
/// <b>Port.</b> <see cref="DEFAULT_PORT"/> is the port of Telnet, and <see cref="DefaultPort"/> overrides it by configuration for a credential domain. The port of a call is the port of the target, else <see cref="NetTillerOptions.Port"/>, else
/// <see cref="DefaultPort"/>, else <see cref="DEFAULT_PORT"/>; the core holds no port number and learns the default of the protocol from the descriptor that the Telnet package registers. The options are validated when they are first used,
/// which for a credential domain that selected Telnet is when the client of the domain is first resolved, because the descriptor carries <see cref="DefaultPort"/>; invalid options fail that resolution, and the start of the host when the options are validated on start
/// (<see cref="NetTillerTelnetBuilderExtensions.UseTelnetProtocol(INetTillerBuilder, string, bool)"/>).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed class TelnetOptions
{
	/// <summary>The protocol key of Telnet: <c>telnet</c>.</summary>
	/// <remarks>The package owns its key, as it owns its default port (<see cref="DEFAULT_PORT"/>): the Telnet transport factory is named by it. The key of the descriptor of the protocol and the value of its telemetry tag are the same text.</remarks>
	public const string PROTOCOL_KEY = "telnet";

	/// <summary>The port of the Telnet protocol: 23.</summary>
	/// <remarks>The default port of a device that is reached over Telnet when neither the target, <see cref="NetTillerOptions.Port"/> nor <see cref="DefaultPort"/> names one.</remarks>
	public const int DEFAULT_PORT = 23;

	/// <summary>Gets or sets whether connections over Telnet are allowed.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool Allow { get; set; }

	/// <summary>Gets or sets the port that Telnet devices are reached on when neither the target nor <see cref="NetTillerOptions.Port"/> names one.</summary>
	/// <value>A port from 1 to 65535, or <see langword="null"/> (the default) for <see cref="DEFAULT_PORT"/>.</value>
	/// <remarks>
	/// The override is read once, when the client of the credential domain is first resolved, and is not followed afterwards. The precedence of the sources is the port of the target, then <see cref="NetTillerOptions.Port"/>, then this value, then
	/// <see cref="DEFAULT_PORT"/>. Binds from <c>NetTiller:Telnet:DefaultPort</c>, or from the section of a keyed credential domain.
	/// </remarks>
	public int? DefaultPort { get; set; }
}
