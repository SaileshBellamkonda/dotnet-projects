// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

namespace GoldBull.Ssh.Certificates.Types;

/// <summary>
/// Presents a certificate and signs with the key it certifies, as a user key or as a host key.
/// </summary>
/// <remarks>
/// <para>
/// The signature follows the rules of the plain key type, so the key may be held anywhere: in memory, in an agent or in a
/// token.
/// </para>
/// <para>
/// Specification: draft-ietf-sshm-cert-03 sections 2.1.5.1 and 3.2.
/// </para>
/// </remarks>
public sealed class SshCertificateSigner : ISshSigner
{
	/// <summary>Creates the signer of a certificate.</summary>
	/// <param name="certificate">The certificate.</param>
	/// <param name="key">The signer of the certified key, which the caller owns.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the certificate does not certify the key.</exception>
	public SshCertificateSigner(SshCertificate certificate, ISshSigner key) => throw new NotImplementedException();

	/// <inheritdoc/>
	public SshPublicKey PublicKey => throw new NotImplementedException();

	/// <inheritdoc/>
	public IReadOnlyList<string> Algorithms => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();
}
