// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp;

/// <summary>The options of SNMP for one credential domain.</summary>
public sealed class SnmpOptions
{
	/// <summary>Gets or sets how long one transmission waits for its reply.</summary>
	/// <value>Five seconds by default.</value>
	public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(5);

	/// <summary>Gets or sets how often a read is sent again when no reply arrives.</summary>
	/// <value>2 by default.</value>
	public int Retries { get; set; } = 2;

	/// <summary>Gets or sets how often a Set is sent again when no reply arrives.</summary>
	/// <value>0 by default, because the agent may have applied a Set whose reply was lost.</value>
	public int SetRetries { get; set; }

	/// <summary>Gets or sets the largest message, in octets, that is sent or accepted.</summary>
	/// <value>1472 by default, which fits an Ethernet frame.</value>
	public int MaxMessageSize { get; set; } = 1472;

	/// <summary>Gets or sets the largest number of variable bindings of one request.</summary>
	/// <value>64 by default.</value>
	public int MaxVarBinds { get; set; } = 64;

	/// <summary>Gets or sets the largest number of variables a walk returns.</summary>
	/// <value>10,000 by default.</value>
	public int MaxWalkResults { get; set; } = 10_000;

	/// <summary>Gets or sets how long a walk may run.</summary>
	/// <value>Five minutes by default.</value>
	public TimeSpan MaxWalkDuration { get; set; } = TimeSpan.FromMinutes(5);

	/// <summary>Gets or sets the version of a device whose platform names none.</summary>
	/// <value><see cref="SnmpVersion.V3"/> by default.</value>
	public SnmpVersion DefaultVersion { get; set; } = SnmpVersion.V3;

	/// <summary>Gets or sets the authentication protocol of SNMPv3.</summary>
	/// <value>
	/// <see cref="SnmpAuthProtocol.Sha256"/> by default. Its secret is the entry <c>usm.auth-secret</c> of <see cref="DeviceCredentials.Additional"/>; the user name is <see cref="DeviceCredentials.Username"/>.
	/// </value>
	/// <remarks>
	/// The security level of a request follows from the two protocols alone; a missing secret is refused and never lowers it. Set <see cref="SnmpAuthProtocol.Sha1"/> for an agent whose user has no SHA-2
	/// protocol (RFC 7860); no other protocol is tried when the agent refuses this one.
	/// </remarks>
	public SnmpAuthProtocol AuthProtocol { get; set; } = SnmpAuthProtocol.Sha256;

	/// <summary>Gets or sets the privacy protocol of SNMPv3.</summary>
	/// <value>
	/// <see cref="SnmpPrivProtocol.Aes128"/> by default. Its secret is the entry <c>usm.priv-secret</c> of <see cref="DeviceCredentials.Additional"/>. Privacy needs authentication.
	/// </value>
	public SnmpPrivProtocol PrivProtocol { get; set; } = SnmpPrivProtocol.Aes128;

	/// <summary>Gets or sets a value indicating whether MD5 authentication may be used.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool AllowLegacyMd5 { get; set; }

	/// <summary>Gets or sets a value indicating whether DES privacy may be used.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool AllowLegacyDes { get; set; }
}
