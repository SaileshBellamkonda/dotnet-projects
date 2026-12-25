// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>
/// Says whether a certificate of a validated path is revoked.
/// </summary>
/// <remarks>
/// <para>
/// It is asked for each certificate below the root. The stapled responses come from the peer: one counts only after
/// its signature, the certificate it names and its time are verified, otherwise it is as if it were absent. An
/// implementation is safe to use from several threads at once.
/// </para>
/// <para>
/// Specification: RFC 6187 sections 2.1 and 5.
/// </para>
/// </remarks>
public interface ISshX509RevocationChecker
{
	/// <summary>Checks one certificate.</summary>
	/// <param name="certificate">The certificate.</param>
	/// <param name="issuer">The certificate that signed it, from the validated path.</param>
	/// <param name="stapledResponses">The DER encoded OCSP responses the peer sent, unverified and in any order.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the status. An exception refuses the key.</returns>
	ValueTask<SshX509RevocationStatus> CheckAsync(
		X509Certificate2 certificate,
		X509Certificate2 issuer,
		IReadOnlyList<ReadOnlyMemory<byte>> stapledResponses,
		CancellationToken cancellationToken = default);
}
