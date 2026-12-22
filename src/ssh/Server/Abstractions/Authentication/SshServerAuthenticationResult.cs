// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>
/// The result of one authentication request.
/// </summary>
/// <remarks>
/// <para>
/// A result that sets nothing rejects.
/// </para>
/// <para>
/// Specification: RFC 4252 section 5.1.
/// </para>
/// </remarks>
public sealed class SshServerAuthenticationResult
{
	/// <summary>Gets what became of the request.</summary>
	/// <value><see cref="SshServerAuthenticationDecision.Rejected"/> by default.</value>
	public SshServerAuthenticationDecision Decision { get; init; }

	/// <summary>Gets the fingerprint of the key that passed.</summary>
	/// <value>
	/// <c>SHA256:</c> and the digest in base64 without padding; <see langword="null"/> when no key is involved. A key
	/// that passed once does not count again in the same sequence.
	/// </value>
	public string? KeyFingerprint { get; init; }

	/// <summary>Gets the restrictions that come with the credential.</summary>
	/// <value>Empty when it has none. Authorization is given them.</value>
	public IReadOnlyList<SshAuthorizedKeyOption> KeyOptions { get; init; } = [];

	/// <summary>Gets the user the method let in, for a request that named none.</summary>
	/// <value>
	/// <see langword="null"/> keeps the user of the request. The libraries use it only when the request had an empty
	/// user name and the decision is <see cref="SshServerAuthenticationDecision.Accepted"/>; authorization is given it.
	/// </value>
	public string? UserName { get; init; }
}
