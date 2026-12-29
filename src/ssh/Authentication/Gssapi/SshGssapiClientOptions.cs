// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Ssh.Authentication.Gssapi;

/// <summary>
/// The settings of the <c>gssapi-with-mic</c> method of a client.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4462 sections 3.4 and 7.1.
/// </para>
/// </remarks>
public sealed class SshGssapiClientOptions
{
	/// <summary>Gets or sets a value that indicates whether the user's credential is delegated to the server.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool DelegateCredentials { get; set; }

	/// <summary>Gets or sets the server name the target name is built from.</summary>
	/// <value>
	/// <see langword="null"/> uses the host name of the connection. When that is an address and no name is set, there is
	/// no secure target name and the method sends nothing.
	/// </value>
	public string? ServerName { get; set; }

	/// <summary>Gets or sets the credential of the user.</summary>
	/// <value><see langword="null"/> uses the credential of the process.</value>
	public NetworkCredential? Credential { get; set; }

	/// <summary>Gets or sets the most tokens this side sends in one exchange.</summary>
	/// <value>10 by default.</value>
	public int MaximumTokenRounds { get; set; } = 10;
}
