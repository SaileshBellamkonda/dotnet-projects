// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Certificates.Types;

/// <summary>
/// Says whether a certificate of a trusted authority has been withdrawn.
/// </summary>
/// <remarks>
/// <para>
/// A verifier asks it, beside <see cref="SshCertificateAuthority.RevokedSerials"/>, for each certificate whose authority
/// signature holds: at every login and host key check, and again before a kept connection is used again. A checker that
/// throws refuses the certificate.
/// </para>
/// <para>
/// An implementation is safe to call for several connections at once.
/// </para>
/// <para>
/// Specification: draft-ietf-sshm-cert-03 section 6, which defines no mechanism; this one is GoldBull design.
/// </para>
/// </remarks>
public interface ISshCertificateRevocationChecker
{
	/// <summary>Says whether a certificate is revoked.</summary>
	/// <param name="certificate">A certificate that its authority did sign.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns <see langword="true"/> when the certificate is revoked.</returns>
	ValueTask<bool> IsRevokedAsync(SshCertificate certificate, CancellationToken cancellationToken = default);
}
