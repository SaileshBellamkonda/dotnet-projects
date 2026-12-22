// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Ssh.Authentication.Gssapi;

/// <summary>
/// The settings of a GSS key exchange method.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4462 section 2.1; RFC 8732 section 5.1.
/// </para>
/// </remarks>
public sealed class SshGssKeyExchangeOptions
{
	/// <summary>Gets or sets a value that indicates whether a client delegates its credential to the server.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool DelegateCredentials { get; set; }

	/// <summary>Gets or sets the credential of a client.</summary>
	/// <value><see langword="null"/> uses the credential of the process.</value>
	/// <remarks>A password set here is held as a managed string, which cannot be cleared from memory.</remarks>
	public NetworkCredential? Credential { get; set; }

	/// <summary>Gets or sets the most tokens one side sends in one exchange.</summary>
	/// <value>10 by default.</value>
	public int MaximumTokenRounds { get; set; } = 10;
}
