// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// The settings of the NETCONF protocol of a credential domain.
/// </summary>
/// <remarks>
/// <para>Specification: RFC 7589 section 2 (TLS, port 6513); the limits are none (GoldBull design).</para>
/// <para>
/// The options bind from a configuration section, for example <c>NetTiller:NetConf</c>; a credential domain (a keyed <see cref="INetTillerBuilder"/>) has options of its own. They are read each time they are used, so a change
/// applies without a restart.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed class NetConfOptions
{
	/// <summary>The protocol key of NETCONF over TLS: <c>netconf-tls</c>.</summary>
	public const string PROTOCOL_KEY = "netconf-tls";

	/// <summary>The port of NETCONF over TLS: 6513.</summary>
	public const int DEFAULT_PORT = 6513;

	/// <summary>The default of <see cref="MaxMessageBytes"/>: 8 MiB.</summary>
	public const int DEFAULT_MAX_MESSAGE_BYTES = 8 * 1024 * 1024;

	/// <summary>The largest value <see cref="MaxMessageBytes"/> takes: 64 MiB.</summary>
	public const int MAX_MESSAGE_BYTES_CEILING = 64 * 1024 * 1024;

	/// <summary>Gets or sets the time one request may take.</summary>
	/// <value>30 seconds by default; more than zero and at most one hour.</value>
	public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets the time the exchange of the <c>hello</c> messages may take.</summary>
	/// <value>10 seconds by default; more than zero and at most one hour.</value>
	public TimeSpan HelloTimeout { get; set; } = TimeSpan.FromSeconds(10);

	/// <summary>Gets or sets the number of bytes of one message of the device that are read at most.</summary>
	/// <value><see cref="DEFAULT_MAX_MESSAGE_BYTES"/> by default; at least 1 and at most <see cref="MAX_MESSAGE_BYTES_CEILING"/>.</value>
	public int MaxMessageBytes { get; set; } = DEFAULT_MAX_MESSAGE_BYTES;

	/// <summary>Gets or sets the time an idle session is kept for reuse.</summary>
	/// <value>5 minutes by default; from one second to one hour. It takes the place of the idle time of the endpoint pool options.</value>
	public TimeSpan SessionIdleTimeout { get; set; } = TimeSpan.FromMinutes(5);

	/// <summary>Gets or sets the longest timeout that a confirmed commit may ask for.</summary>
	/// <value>One hour by default; from one second to 24 hours.</value>
	public TimeSpan MaxConfirmTimeout { get; set; } = TimeSpan.FromHours(1);

	/// <summary>Gets the TLS settings of the connections of the credential domain.</summary>
	/// <value>A new instance with its defaults; configuration binds into it.</value>
	public NetConfTlsOptions Tls { get; } = new();

	/// <summary>Gets the table that the detection of the device type reads: the name of a YANG module, and the device type of a device that has it.</summary>
	/// <value>Module names mapped to device types. It starts with the rows that the package ships, of which there are none.</value>
	/// <remarks>Module names are compared by their exact characters. A device that names modules, none of them in the table, is detected as <c>endpoint_only</c>.</remarks>
	public IDictionary<string, string> DetectionModules { get; } = new Dictionary<string, string>(NetConfDetectionTable.Shipped, StringComparer.Ordinal);
}
