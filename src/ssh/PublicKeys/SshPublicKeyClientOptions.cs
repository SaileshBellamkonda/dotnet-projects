// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.PublicKeys;

/// <summary>
/// The settings of the client side of the public key subsystem.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4819 section 3.4; RFC 7076 section 3.
/// </para>
/// </remarks>
public sealed class SshPublicKeyClientOptions
{
	/// <summary>Gets or sets the version asked for.</summary>
	/// <value>
	/// 2, the default, opens <c>publickey</c>; 3 opens <c>publickey@p6r.com</c>, which certificates need.
	/// </value>
	public int Version { get; set; } = 2;

	/// <summary>Gets or sets the longest packet accepted from the server.</summary>
	/// <value>The default is 262144.</value>
	public int MaximumPacketLength { get; set; } = 262144;
}
