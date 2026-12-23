// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;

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

	/// <summary>Gets the fingerprint of the key of the request.</summary>
	/// <value>
	/// <c>SHA256:</c> and the digest in base64 without padding; <see langword="null"/> when no key is involved. A key
	/// that passed once does not count again in the same sequence. The audit event of the attempt carries it, also for
	/// one that was rejected.
	/// </value>
	public string? KeyFingerprint { get; init; }

	/// <summary>Gets the key of the user that the request authenticated with.</summary>
	/// <value>
	/// <see langword="null"/> when no key of the user is involved. A method sets it with
	/// <see cref="SshServerAuthenticationDecision.Accepted"/> once the client has proved that it holds the private half;
	/// the key use recorder is told of it when the login succeeds. Its blob stays valid after the request.
	/// </value>
	public SshPublicKey? PublicKey { get; init; }

	/// <summary>Gets the restrictions that come with the credential.</summary>
	/// <value>Empty when it has none. Authorization is given them.</value>
	public IReadOnlyList<SshAuthorizedKeyOption> KeyOptions { get; init; } = [];

	/// <summary>Gets the user the method let in, for a request that named none.</summary>
	/// <value>
	/// <see langword="null"/> keeps the user of the request. The libraries use it only when the request had an empty
	/// user name and the decision is <see cref="SshServerAuthenticationDecision.Accepted"/>; authorization is given it.
	/// </value>
	public string? UserName { get; init; }

	/// <summary>Gets further named values for the audit event of the attempt.</summary>
	/// <value>
	/// Empty by default, such as the host a client says it is on. They hold no secret. The event takes the first 16 by
	/// name, leaves out a name of over 64 characters and cuts a value to 512. Text of a peer is held as it was received;
	/// a sink escapes it.
	/// </value>
	public IReadOnlyDictionary<string, string> AuditProperties { get; init; } = ReadOnlyDictionary<string, string>.Empty;
}
