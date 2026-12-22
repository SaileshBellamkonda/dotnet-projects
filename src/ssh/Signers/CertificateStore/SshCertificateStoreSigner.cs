// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Ssh.Signers.CertificateStore;

/// <summary>
/// Signs with the private key of a certificate in the platform's certificate store, selected by thumbprint.
/// </summary>
/// <remarks>
/// <para>
/// The public key is the certificate's key as a plain SSH key, not an X.509 certificate key. The private key is used
/// where the store keeps it and is never exported, so a key marked as not exportable works. Only the certificate of the
/// configured thumbprint is opened.
/// </para>
/// <para>
/// An RSA key signs <c>rsa-sha2-512</c> and <c>rsa-sha2-256</c>, never <c>ssh-rsa</c>; an ECDSA key signs the name of
/// its curve.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshCertificateStoreSigner : ISshSigner, IDisposable
{
	/// <summary>Initializes a new instance of the <see cref="SshCertificateStoreSigner"/> class.</summary>
	/// <param name="thumbprint">The thumbprint of the certificate, as <see cref="X509Certificate2.Thumbprint"/> gives it.</param>
	/// <param name="storeName">The store.</param>
	/// <param name="storeLocation">Whose store.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="thumbprint"/> is <see langword="null"/> or blank.</exception>
	/// <exception cref="SshKeyException">
	/// Thrown with <see cref="SshKeyFailure.KeyNotFound"/>, naming the thumbprint, when the store has no such certificate
	/// or the certificate has no private key, and with <see cref="SshKeyFailure.Unsupported"/> when its key is neither
	/// RSA nor ECDSA on nistp256, nistp384 or nistp521.
	/// </exception>
	public SshCertificateStoreSigner(string thumbprint, StoreName storeName = StoreName.My, StoreLocation storeLocation = StoreLocation.CurrentUser) =>
		throw new NotImplementedException();

	/// <inheritdoc />
#pragma warning disable CA1065 // Unimplemented, like every member here.
	public SshPublicKey PublicKey => throw new NotImplementedException();
#pragma warning restore CA1065

	/// <inheritdoc />
	public IReadOnlyList<string> Algorithms { get; } = [];

	/// <inheritdoc />
	public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <summary>Releases the key handle.</summary>
#pragma warning disable CA1065 // Unimplemented, like every member here.
	public void Dispose() => throw new NotImplementedException();
#pragma warning restore CA1065
}
