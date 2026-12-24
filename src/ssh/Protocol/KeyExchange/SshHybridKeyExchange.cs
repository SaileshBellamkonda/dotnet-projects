// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Algorithms;

namespace GoldBull.Ssh.Protocol.KeyExchange;

/// <summary>
/// The methods that combine ML-KEM with elliptic curve Diffie-Hellman. They are offered where the platform has ML-KEM.
/// </summary>
/// <remarks>
/// <para>
/// The client sends its ML-KEM encapsulation key and its point in one string; the server answers with the ciphertext and
/// its point. The shared secret is the hash of both secrets and is encoded as a string. Every exchange uses new keys and
/// a new encapsulation.
/// </para>
/// <para>
/// Where <see cref="MLKem.IsSupported"/> is <see langword="false"/> the libraries do not register these methods, and a
/// connection agrees on another one. A method added by hand on such a platform is offered, and an exchange that picks it
/// ends with <see cref="SshDisconnectReason.KeyExchangeFailed"/>.
/// </para>
/// <para>
/// Specification: RFC 10042 sections 2.1, 2.3, 2.4 and 2.5.
/// </para>
/// </remarks>
public sealed class SshHybridKeyExchange : ISshKeyExchangeAlgorithm
{
	private readonly MLKemAlgorithm _kem;
	private readonly ECCurve _curve;

	private SshHybridKeyExchange(string name, MLKemAlgorithm kem, ECCurve curve, SshSha2Hash hash, int securityStrength)
	{
		Name = name;
		_kem = kem;
		_curve = curve;
		Hash = hash;
		SecurityStrength = securityStrength;
	}

	/// <summary>Gets <c>mlkem768nistp256-sha256</c>.</summary>
	/// <value>ML-KEM-768 with nistp256 and SHA-256.</value>
	// Gap ALG-G18.
	public static SshHybridKeyExchange MlKem768NistP256 { get; } =
		new(SshKeyExchangeNames.MLKEM768_NISTP256_SHA256, MLKemAlgorithm.MLKem768, ECCurve.NamedCurves.nistP256, SshSha2Hash.Sha256, 192);

	/// <summary>Gets <c>mlkem1024nistp384-sha384</c>.</summary>
	/// <value>ML-KEM-1024 with nistp384 and SHA-384.</value>
	public static SshHybridKeyExchange MlKem1024NistP384 { get; } =
		new(SshKeyExchangeNames.MLKEM1024_NISTP384_SHA384, MLKemAlgorithm.MLKem1024, ECCurve.NamedCurves.nistP384, SshSha2Hash.Sha384, 256);

	/// <inheritdoc />
	public string Name { get; }

	/// <inheritdoc />
	public ISshHash Hash { get; }

	/// <inheritdoc />
	public SshSharedSecretEncoding SharedSecretEncoding => SshSharedSecretEncoding.ByteString;

	/// <inheritdoc />
	public SshServerProof ServerProof => SshServerProof.HostSignature;

	/// <inheritdoc />
	public SshHostKeyCapabilities RequiredHostKeyCapabilities => SshHostKeyCapabilities.Signature;

	/// <inheritdoc />
	/// <remarks>The strength of the ML-KEM parameter set: an attacker has to break both parts.</remarks>
	public int SecurityStrength { get; }

	/// <inheritdoc />
	public IReadOnlyList<SshMessageDeclaration> Messages => SshExchangeMessages.InitAndReply;

	/// <summary>Combines the two secrets of an exchange into the shared secret.</summary>
	/// <param name="postQuantumSecret">The ML-KEM secret.</param>
	/// <param name="classicalSecret">The x coordinate of the elliptic curve secret, at the length of the curve.</param>
	/// <returns>The hash of the first followed by the second. The caller erases it.</returns>
	public byte[] CombineSecrets(ReadOnlySpan<byte> postQuantumSecret, ReadOnlySpan<byte> classicalSecret)
	{
		using ISshIncrementalHash hash = Hash.CreateIncremental();
		hash.Append(postQuantumSecret);
		hash.Append(classicalSecret);
		byte[] combined = new byte[Hash.HashLength];
		hash.GetHashAndReset(combined);

		return combined;
	}

	/// <inheritdoc />
	public async ValueTask<SshKeyExchangeResult> RunClientAsync(ISshClientKeyExchangeContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);
		using MLKem key = MLKem.GenerateKey(_kem);
		using SshEcdhKeyPair pair = new(_curve);
		byte[] value = [.. key.ExportEncapsulationKey(), .. pair.PublicPoint.Span];

		return await SshExchangeMessages
			.RunClientAsync(context, this, value, answer => Decapsulate(key, pair, answer.Span), cancellationToken)
			.ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async ValueTask<SshKeyExchangeResult> RunServerAsync(ISshServerKeyExchangeContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);
		using SshEcdhKeyPair pair = new(_curve);

		return await SshExchangeMessages
			.RunServerAsync(context, this, value => Encapsulate(pair, value.Span), cancellationToken)
			.ConfigureAwait(false);
	}

	// The server's part: its answer and the shared secret, from the key and the point of the client.
	private (byte[] Answer, byte[] Secret) Encapsulate(SshEcdhKeyPair pair, ReadOnlySpan<byte> value)
	{
		int length = _kem.EncapsulationKeySizeInBytes;

		if (value.Length != length + pair.PublicPoint.Length)
		{
			throw SshExchangeMessages.Failed("The keys of the client have another length.");
		}

		byte[] classical = pair.ComputeSharedSecret(value[length..]);
		byte[] postQuantum = new byte[_kem.SharedSecretSizeInBytes];

		try
		{
			// The platform runs the checks of FIPS 203 on the key.
			using MLKem key = MLKem.ImportEncapsulationKey(_kem, value[..length]);
			byte[] ciphertext = new byte[_kem.CiphertextSizeInBytes];
			key.Encapsulate(ciphertext, postQuantum);

			return ([.. ciphertext, .. pair.PublicPoint.Span], CombineSecrets(postQuantum, classical));
		}
		catch (CryptographicException exception)
		{
			// Gap ALG-G6.
			throw SshExchangeMessages.Failed("The encapsulation key of the client was refused.", exception);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(classical);
			CryptographicOperations.ZeroMemory(postQuantum);
		}
	}

	// The client's part: the shared secret, from the ciphertext and the point of the server.
	private byte[] Decapsulate(MLKem key, SshEcdhKeyPair pair, ReadOnlySpan<byte> answer)
	{
		int length = _kem.CiphertextSizeInBytes;

		if (answer.Length != length + pair.PublicPoint.Length)
		{
			throw SshExchangeMessages.Failed("The reply of the server has another length.");
		}

		byte[] classical = pair.ComputeSharedSecret(answer[length..]);
		byte[] postQuantum = new byte[_kem.SharedSecretSizeInBytes];

		try
		{
			key.Decapsulate(answer[..length], postQuantum);

			return CombineSecrets(postQuantum, classical);
		}
		catch (CryptographicException exception)
		{
			throw SshExchangeMessages.Failed("The ciphertext of the server was refused.", exception);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(classical);
			CryptographicOperations.ZeroMemory(postQuantum);
		}
	}
}
