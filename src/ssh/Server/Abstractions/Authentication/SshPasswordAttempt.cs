// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>
/// A password a client offers for a user.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4252 section 8.
/// </para>
/// </remarks>
public sealed class SshPasswordAttempt
{
	/// <summary>Gets the user.</summary>
	/// <value>Untrusted until the request passed.</value>
	public required string UserName { get; init; }

	/// <summary>Gets the password.</summary>
	/// <value>It is valid until the verifier's task completes and is zeroed then.</value>
	public required ReadOnlyMemory<char> Password { get; init; }

	/// <summary>Gets the address of the client.</summary>
	/// <value><see langword="null"/> when the carrier has none.</value>
	public EndPoint? RemoteEndPoint { get; init; }
}
