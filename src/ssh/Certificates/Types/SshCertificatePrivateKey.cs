// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

namespace GoldBull.Ssh.Certificates.Types;

/// <summary>
/// A private key together with its certificate, which an agent can be given.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="ExportAgentPrivateKey"/> writes the certificate form: the type, the certificate and then the private
/// fields, <c>mpint d, iqmp, p, q</c> for RSA and <c>mpint d</c> for ECDSA. The key types that
/// <see cref="SshCertificateAlgorithmsBuilderExtensions.AddCertificates"/> adds read it back.
/// </para>
/// <para>
/// Specification: draft-ietf-sshm-cert-03 section 2.5.
/// </para>
/// </remarks>
public sealed class SshCertificatePrivateKey : ISshPrivateKey
{
	/// <summary>Creates the pair.</summary>
	/// <param name="certificate">The certificate.</param>
	/// <param name="key">The certified private key, which this instance then owns.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the certificate does not certify the key.</exception>
	public SshCertificatePrivateKey(SshCertificate certificate, ISshPrivateKey key) => throw new NotImplementedException();

	/// <inheritdoc/>
	public SshPublicKey PublicKey => throw new NotImplementedException();

	/// <inheritdoc/>
	public IReadOnlyList<string> Algorithms => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc/>
	/// <returns>
	/// The buffer the certified key exports, without the certificate. The caller owns it and zeroes it after use; this
	/// instance keeps no copy.
	/// </returns>
	public Memory<byte> ExportPkcs8PrivateKey() => throw new NotImplementedException();

	/// <inheritdoc/>
	/// <returns>
	/// A new buffer that holds the certificate form. The caller owns it and zeroes it after use. This instance zeroes
	/// every other buffer of private fields it uses to make it, the export of the certified key among them, also when it
	/// fails.
	/// </returns>
	public Memory<byte> ExportAgentPrivateKey() => throw new NotImplementedException();

	/// <inheritdoc/>
	public void Dispose() => throw new NotImplementedException();
}
