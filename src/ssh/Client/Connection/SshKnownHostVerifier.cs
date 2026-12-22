// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Connection;

/// <summary>
/// Judges a host key by the entries of a known-hosts store.
/// </summary>
/// <remarks>
/// <para>
/// A client uses one over its registered <see cref="ISshKnownHostStore"/> when no other verifier is selected, and it
/// refuses every key when no store is registered. Construct one to judge the host of one connection by another store,
/// through <see cref="SshHostTrust"/>.
/// </para>
/// <para>
/// The entries of the host name and port decide: a revoked key is <see cref="SshHostKeyDecision.Revoked"/>, even when
/// an entry also trusts it; a trusted key is <see cref="SshHostKeyDecision.Trusted"/>; another trusted key makes it
/// <see cref="SshHostKeyDecision.Changed"/>, with the stored key and where it is; and no entry leaves it
/// <see cref="SshHostKeyDecision.Unknown"/>. It never adds an entry.
/// </para>
/// <para>
/// Specification: RFC 4251 sections 4.1 and 9.3.4.
/// </para>
/// </remarks>
public sealed class SshKnownHostVerifier : ISshHostKeyVerifier
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SshKnownHostVerifier"/> class.
	/// </summary>
	/// <param name="store">The store of the keys.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="store"/> is <see langword="null"/>.</exception>
	public SshKnownHostVerifier(ISshKnownHostStore store) => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
