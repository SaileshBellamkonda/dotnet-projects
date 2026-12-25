// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>
/// Decides whether a certificate chain leads to a trusted root and may be used for a purpose. Revocation and the host
/// name are checked apart.
/// </summary>
/// <remarks>
/// <para>
/// An implementation replaces every check of <see cref="SshX509ChainValidator"/>, key usage and extended key usage
/// included. It is safe to use from several threads at once.
/// </para>
/// <para>
/// Specification: RFC 6187 sections 2.1 and 2.2; RFC 5280 section 6.
/// </para>
/// </remarks>
public interface ISshX509ChainValidator
{
	/// <summary>Validates a chain.</summary>
	/// <param name="certificates">The sender's certificate first, then the intermediates the peer sent. They are untrusted.</param>
	/// <param name="purpose">What the certificate is used for.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the result. An exception refuses the key.</returns>
	ValueTask<SshX509ChainResult> ValidateAsync(IReadOnlyList<X509Certificate2> certificates, SshX509Purpose purpose, CancellationToken cancellationToken = default);
}
