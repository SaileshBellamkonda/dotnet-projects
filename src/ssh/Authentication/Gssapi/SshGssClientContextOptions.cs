// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Ssh.Authentication.Gssapi;

/// <summary>
/// What a client asks of a security context.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4462 sections 3.4, 7.1 and 7.2; RFC 8732 section 5.1.
/// </para>
/// </remarks>
public sealed class SshGssClientContextOptions
{
	/// <summary>Gets the name of the service to authenticate to.</summary>
	/// <value>
	/// <c>host@</c> followed by the server name as the caller gave it, never a name that a DNS lookup produced.
	/// </value>
	public required string TargetName { get; init; }

	/// <summary>Gets a value that indicates whether the credential is delegated to the server.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool DelegateCredentials { get; init; }

	/// <summary>Gets a value that indicates whether the server has to authenticate as well.</summary>
	/// <value><see langword="true"/> for key exchange, <see langword="false"/> for user authentication.</value>
	public bool RequireMutualAuthentication { get; init; }

	/// <summary>Gets the credential of the user.</summary>
	/// <value><see langword="null"/> uses the credential of the process, such as its Kerberos ticket.</value>
	public NetworkCredential? Credential { get; init; }
}
