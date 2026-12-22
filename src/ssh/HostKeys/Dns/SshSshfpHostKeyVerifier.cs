// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.HostKeys.Dns;

/// <summary>
/// Verifies a host key against SSHFP records, alone or with a local verifier such as one over a known host store.
/// </summary>
/// <remarks>
/// <para>
/// Only a validated answer that arrived securely counts. Among its records for the key's algorithm, those of the best
/// supported fingerprint type decide: SHA-256 before SHA-1, unknown types skipped. A match is
/// <see cref="SshHostKeyDecision.Trusted"/> and no match is <see cref="SshHostKeyDecision.Rejected"/>. A failed
/// lookup, an unvalidated answer or one with no usable record is <see cref="SshHostKeyDecision.Unknown"/>.
/// </para>
/// <para>
/// With a local verifier, any decision of the source asked first but <see cref="SshHostKeyDecision.Unknown"/> is
/// final, except that a <see cref="SshHostKeyDecision.Revoked"/> of the local verifier wins in either order.
/// </para>
/// <para>
/// Specification: RFC 4255 sections 2 to 3; RFC 6594 section 4.1.
/// </para>
/// </remarks>
public sealed class SshSshfpHostKeyVerifier : ISshHostKeyVerifier
{
	/// <summary>Initializes a new instance of the <see cref="SshSshfpHostKeyVerifier"/> class.</summary>
	/// <param name="resolver">What looks up the records.</param>
	/// <param name="local">The verifier DNS is combined with, or <see langword="null"/> for DNS alone.</param>
	/// <param name="options">The order and strictness, or <see langword="null"/> for the defaults.</param>
	/// <param name="logger">Where failed lookups and refusals are logged.</param>
	public SshSshfpHostKeyVerifier(
		ISshSshfpResolver resolver,
		ISshHostKeyVerifier? local = null,
		SshSshfpOptions? options = null,
		ILogger<SshSshfpHostKeyVerifier>? logger = null) => throw new NotImplementedException();

	/// <inheritdoc />
	public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();
}
