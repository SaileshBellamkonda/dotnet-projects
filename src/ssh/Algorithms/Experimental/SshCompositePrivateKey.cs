// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Security.Cryptography;

using GoldBull.Ssh.Algorithms.Experimental.MlDsa;

namespace GoldBull.Ssh.Algorithms.Experimental;

/// <summary>
/// An <c>ssh-mldsa87-p384</c> private key: an ML-DSA-87 key and an ECDSA key that sign together.
/// </summary>
/// <remarks>
/// <para>
/// Both keys are made for the composite and for nothing else, so there is no way to build one from a key that exists. A
/// stored key is read back by its key type.
/// </para>
/// <para>
/// Specification: draft-ietf-sshm-composite-sigs-01 sections 4.1.2, 4.2 and 7.
/// </para>
/// </remarks>
public sealed class SshCompositePrivateKey : ISshPrivateKey
{
	private readonly MLDsa _mlDsa;
	private readonly ECDsa _ecdsa;

	// .NET does not promise that a key object can be used from several threads at once.
	private readonly Lock _gate = new();

	private SshCompositePrivateKey(MLDsa mlDsa, ECDsa ecdsa)
	{
		MlDsaPublicKey = mlDsa.ExportMLDsaPublicKey();
		PublicKey = SshComposite.PublicKey(MlDsaPublicKey, ecdsa.ExportParameters(includePrivateParameters: false).Q);
		_mlDsa = mlDsa;
		_ecdsa = ecdsa;
	}

	/// <inheritdoc/>
	public SshPublicKey PublicKey { get; }

	/// <inheritdoc/>
	public IReadOnlyList<string> Algorithms { get; } = [SshComposite.NAME];

	internal byte[] MlDsaPublicKey { get; }

	/// <summary>Makes a new key.</summary>
	/// <returns>The key.</returns>
	/// <exception cref="PlatformNotSupportedException">Thrown when the platform has no ML-DSA.</exception>
	public static SshCompositePrivateKey Generate()
	{
		if (!MLDsa.IsSupported)
		{
			throw new PlatformNotSupportedException("The platform has no ML-DSA.");
		}

		MLDsa mlDsa = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa87);
		ECDsa? ecdsa = null;

		try
		{
			ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP384);

			return new SshCompositePrivateKey(mlDsa, ecdsa);
		}
		catch
		{
			mlDsa.Dispose();
			ecdsa?.Dispose();

			throw;
		}
	}

	/// <inheritdoc/>
	public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
	{
		if (algorithm != SshComposite.NAME)
		{
			throw SshPostQuantumEncoding.OtherAlgorithm(algorithm);
		}

		cancellationToken.ThrowIfCancellationRequested();
		byte[] message = SshComposite.Message(data.Span);
		byte[] mlDsaSignature;
		byte[] ecdsaSignature;

		try
		{
			lock (_gate)
			{
				mlDsaSignature = new byte[_mlDsa.Algorithm.SignatureSizeInBytes];
				_mlDsa.SignData(message, mlDsaSignature, SshComposite.Label);
				ecdsaSignature = _ecdsa.SignData(message, HashAlgorithmName.SHA384);
			}
		}
		catch (CryptographicException exception)
		{
			throw new SshKeyException("The key could not sign.", exception);
		}

		return ValueTask.FromResult<ReadOnlyMemory<byte>>(
			SshPostQuantumEncoding.Blob(SshComposite.NAME, SshComposite.SignatureValue(mlDsaSignature, ecdsaSignature)));
	}

	/// <inheritdoc/>
	/// <exception cref="SshKeyException">Thrown when the key does not allow its export.</exception>
	public Memory<byte> ExportPkcs8PrivateKey()
	{
		byte[] seed = [];
		ECParameters ecdsa = default;

		try
		{
			lock (_gate)
			{
				seed = new byte[_mlDsa.Algorithm.PrivateSeedSizeInBytes];
				_mlDsa.ExportMLDsaPrivateSeed(seed);
				ecdsa = _ecdsa.ExportParameters(includePrivateParameters: true);
			}

			return SshCompositePrivateKeyInfo.Write(seed, ecdsa.D);
		}
		catch (CryptographicException exception)
		{
			throw SshPostQuantumEncoding.NoExport(exception);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(seed);
			CryptographicOperations.ZeroMemory(ecdsa.D);
		}
	}

	/// <inheritdoc/>
	/// <exception cref="SshKeyException">Thrown when the key does not allow its export.</exception>
	public Memory<byte> ExportAgentPrivateKey()
	{
		byte[] secret = [];
		ECParameters ecdsa = default;

		try
		{
			int seedLength;

			lock (_gate)
			{
				seedLength = _mlDsa.Algorithm.PrivateSeedSizeInBytes;
				ecdsa = _ecdsa.ExportParameters(includePrivateParameters: true);

				// d as an mpint: a length, a zero when the top bit is set, and the digits.
				ReadOnlySpan<byte> digits = ecdsa.D.AsSpan().TrimStart((byte)0);
				int sign = !digits.IsEmpty && digits[0] >= 0x80 ? 1 : 0;
				secret = new byte[seedLength + sizeof(uint) + sign + digits.Length];
				_mlDsa.ExportMLDsaPrivateSeed(secret.AsSpan(0, seedLength));
				BinaryPrimitives.WriteUInt32BigEndian(secret.AsSpan(seedLength), (uint)(sign + digits.Length));
				digits.CopyTo(secret.AsSpan(seedLength + sizeof(uint) + sign));
			}

			SshPostQuantumEncoding.TryRead(PublicKey.Blob.Span, SshComposite.NAME, out ReadOnlySpan<byte> publicValue);

			return SshPostQuantumEncoding.AgentForm(publicValue, secret);
		}
		catch (CryptographicException exception)
		{
			throw SshPostQuantumEncoding.NoExport(exception);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(secret);
			CryptographicOperations.ZeroMemory(ecdsa.D);
		}
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		lock (_gate)
		{
			_mlDsa.Dispose();
			_ecdsa.Dispose();
		}
	}

	// The key takes the ECDSA key, and makes its ML-DSA key from the seed.
	internal static SshCompositePrivateKey Import(ReadOnlySpan<byte> seed, ECDsa ecdsa)
	{
		MLDsa mlDsa = MLDsa.ImportMLDsaPrivateSeed(MLDsaAlgorithm.MLDsa87, seed);

		try
		{
			return new SshCompositePrivateKey(mlDsa, ecdsa);
		}
		catch
		{
			mlDsa.Dispose();

			throw;
		}
	}
}
