// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>
/// An X.509 certificate key: the sender's certificate chain and the OCSP responses sent with it.
/// </summary>
/// <remarks>
/// <para>
/// The first certificate holds the key and fits the format name; each further one certifies the one before it. A blob
/// that breaks this, that carries more OCSP responses than certificates, that exceeds the limits or that has bytes left
/// over is malformed. Reading it proves nothing about trust: the verifiers of this package decide that.
/// </para>
/// <para>
/// Specification: RFC 6187 sections 2 and 2.1.
/// </para>
/// </remarks>
public sealed class SshX509PublicKey : IDisposable
{
	/// <summary>Initializes a new instance of the <see cref="SshX509PublicKey"/> class.</summary>
	/// <param name="format">The format name, one of <see cref="SshX509AlgorithmNames"/>.</param>
	/// <param name="certificates">The sender's certificate first, then the certificates that certify it.</param>
	/// <param name="ocspResponses">DER encoded OCSP responses, at most one per certificate, in any order.</param>
	/// <exception cref="ArgumentException">Thrown when the certificates do not form such a chain.</exception>
	public SshX509PublicKey(string format, IReadOnlyList<X509Certificate2> certificates, IReadOnlyList<ReadOnlyMemory<byte>>? ocspResponses = null) => throw new NotImplementedException();

	/// <summary>Gets the format name.</summary>
	/// <value>The name the blob starts with.</value>
	public string Format { get; } = string.Empty;

	/// <summary>Gets the certificates.</summary>
	/// <value>The sender's certificate first. The bytes are those received.</value>
	public IReadOnlyList<X509Certificate2> Certificates { get; } = [];

	/// <summary>Gets the OCSP responses.</summary>
	/// <value>DER encoded, as received and not yet verified.</value>
	public IReadOnlyList<ReadOnlyMemory<byte>> OcspResponses { get; } = [];

	/// <summary>Reads a public key blob.</summary>
	/// <param name="publicKey">The key.</param>
	/// <param name="limits">The limits, or <see langword="null"/> for the defaults.</param>
	/// <returns>The chain and the responses. The caller disposes it.</returns>
	/// <exception cref="SshKeyException">Thrown when the blob is malformed or exceeds a limit.</exception>
	public static SshX509PublicKey Parse(SshPublicKey publicKey, SshX509Limits? limits = null) => throw new NotImplementedException();

	/// <summary>Writes the public key blob.</summary>
	/// <returns>The key, whose type is <see cref="Format"/>.</returns>
	public SshPublicKey ToPublicKey() => throw new NotImplementedException();

	/// <summary>Disposes the certificates.</summary>
#pragma warning disable CA1065 // Unimplemented, like every member here.
	public void Dispose() => throw new NotImplementedException();
#pragma warning restore CA1065
}
