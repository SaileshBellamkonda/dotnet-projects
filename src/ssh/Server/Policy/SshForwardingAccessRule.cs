// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Policy;

/// <summary>
/// A rule about connecting to a target or listening on a place.
/// </summary>
/// <remarks>
/// <para>
/// A network is compared with the resolved address that is then connected to or listened on, never with the name the
/// peer sent. An IPv4-mapped IPv6 address is compared as its IPv4 address.
/// </para>
/// <para>
/// Specification: RFC 4254 section 7.
/// </para>
/// </remarks>
public sealed class SshForwardingAccessRule
{
	/// <summary>Gets or sets what the rule does.</summary>
	/// <value><see cref="SshAccessRuleEffect.Deny"/> by default.</value>
	public SshAccessRuleEffect Effect { get; set; }

	/// <summary>Gets or sets what the rule is about.</summary>
	/// <value><see cref="SshForwardingOperation.Connect"/> by default.</value>
	public SshForwardingOperation Operation { get; set; }

	/// <summary>Gets or sets the addresses the rule is for.</summary>
	/// <value>
	/// A network in CIDR form; <see langword="null"/>, the default, for every address. A server does not start with one
	/// it cannot read.
	/// </value>
	public string? Network { get; set; }

	/// <summary>Gets or sets the port the rule is for.</summary>
	/// <value><see langword="null"/>, the default, for every port.</value>
	public int? Port { get; set; }

	/// <summary>Gets or sets the forwarding protocol the rule is for.</summary>
	/// <value>
	/// The <see cref="ISshForwardingProtocol.Name"/>; <see langword="null"/>, the default, for every one. A request
	/// without a network address, such as agent forwarding, is allowed only by a rule that names its protocol.
	/// </value>
	public string? ProtocolName { get; set; }

	/// <summary>Gets or sets the user the rule is for.</summary>
	/// <value><see langword="null"/>, the default, for every user.</value>
	public string? UserName { get; set; }
}
