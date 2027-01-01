// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Pkcs;

namespace GoldBull.Ssh.Algorithms.BouncyCastle;

/// <summary>
/// An Ed25519 private key that signs for <c>ssh-ed25519</c>.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 8709 section 6; RFC 9987 section 5.2.
/// </para>
/// </remarks>
internal sealed class SshEd25519PrivateKey : ISshPrivateKey
{
	private readonly byte[] _seed;
	private readonly byte[] _publicKey;
	private bool _disposed;

	/// <summary>Initializes a new instance of the <see cref="SshEd25519PrivateKey"/> class.</summary>
	/// <param name="seed">The 32-byte private key of RFC 8032 section 5.1.5, which is copied.</param>
	public SshEd25519PrivateKey(ReadOnlySpan<byte> seed)
	{
		_seed = seed.ToArray();
		_publicKey = new Ed25519PrivateKeyParameters(_seed).GeneratePublicKey().GetEncoded();
		PublicKey = new SshPublicKey { KeyType = SshEd25519Encoding.NAME, Blob = SshEd25519Encoding.Encode(_publicKey) };
	}

	/// <inheritdoc/>
	public SshPublicKey PublicKey { get; }

	/// <inheritdoc/>
	public IReadOnlyList<string> Algorithms { get; } = [SshEd25519Encoding.NAME];

	/// <inheritdoc/>
	public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);
		cancellationToken.ThrowIfCancellationRequested();
		if (algorithm != SshEd25519Encoding.NAME)
		{
			throw new SshKeyException("An Ed25519 key signs for ssh-ed25519 only.") { Failure = SshKeyFailure.AlgorithmNotSupported };
		}

		Ed25519Signer signer = new();
		signer.Init(forSigning: true, new Ed25519PrivateKeyParameters(_seed));
		signer.BlockUpdate(data.Span);
		return new ValueTask<ReadOnlyMemory<byte>>(SshEd25519Encoding.Encode(signer.GenerateSignature()));
	}

	/// <inheritdoc/>
	public Memory<byte> ExportPkcs8PrivateKey()
	{
		ObjectDisposedException.ThrowIf(_disposed, this);
		return PrivateKeyInfoFactory.CreatePrivateKeyInfo(new Ed25519PrivateKeyParameters(_seed)).GetDerEncoded();
	}

	/// <inheritdoc/>
	public Memory<byte> ExportAgentPrivateKey()
	{
		ObjectDisposedException.ThrowIf(_disposed, this);

		// RFC 9987 section 5.2: string ENC(A), string k || ENC(A).
		byte[] both = [.. _seed, .. _publicKey];
		byte[] fields = SshExchangeData.Strings(_publicKey, both);
		CryptographicOperations.ZeroMemory(both);
		return fields;
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		CryptographicOperations.ZeroMemory(_seed);
		_disposed = true;
	}
}
