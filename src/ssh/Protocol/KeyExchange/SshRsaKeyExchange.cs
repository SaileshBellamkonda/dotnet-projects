// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Algorithms;
using GoldBull.Ssh.Protocol.Keys;
using GoldBull.Ssh.Protocol.Transport;

namespace GoldBull.Ssh.Protocol.KeyExchange;

/// <summary>The <c>rsa2048-sha256</c> method. It is not offered unless it is registered.</summary>
/// <remarks>
/// <para>
/// The server sends its host key and a transient RSA key, the client sends the shared secret encrypted with that key,
/// and the server answers with its signature over the exchange hash. A new transient key is made for every exchange, and
/// a transient key that is also a host key is refused.
/// </para>
/// <para>
/// The method has no forward secrecy: who later learns a transient private key can read the recorded session.
/// </para>
/// <para>
/// Specification: RFC 4432 sections 3 to 6 and 8.
/// </para>
/// </remarks>
public sealed class SshRsaKeyExchange : ISshKeyExchangeAlgorithm
{
	private const byte PUBLIC_KEY = 30;
	private const byte SECRET = 31;
	private const byte DONE = 32;
	private const int TRANSIENT_KEY_BITS = 2048;
	private const string DECRYPTION_FAILED = "The shared secret could not be decrypted.";

	private static readonly IReadOnlyList<SshMessageDeclaration> _messages =
	[
		new(PUBLIC_KEY, SentByServer: true, MaximumCount: 1),
		new(SECRET, SentByServer: false, MaximumCount: 1),
		new(DONE, SentByServer: true, MaximumCount: 1),
	];

	/// <summary>Gets or initializes where the transient keys come from.</summary>
	/// <value>
	/// Each call returns the PKCS #8 encoding of an RSA private key of at least 2048 bits, which the method erases after
	/// use. It is called for every exchange, and also when the server options are validated.
	/// <see langword="null"/>, the default, makes a new 2048-bit key for every exchange.
	/// </value>
	public Func<byte[]>? TransientKeySource { get; init; }

	/// <inheritdoc />
	public string Name => "rsa2048-sha256";

	/// <inheritdoc />
	public ISshHash Hash => SshSha2Hash.Sha256;

	/// <inheritdoc />
	public SshSharedSecretEncoding SharedSecretEncoding => SshSharedSecretEncoding.Mpint;

	/// <inheritdoc />
	public SshServerProof ServerProof => SshServerProof.HostSignature;

	/// <inheritdoc />
	public SshHostKeyCapabilities RequiredHostKeyCapabilities => SshHostKeyCapabilities.Signature;

	/// <inheritdoc />
	public int SecurityStrength => 112;

	/// <inheritdoc />
	public IReadOnlyList<SshMessageDeclaration> Messages => _messages;

	/// <inheritdoc />
	public async ValueTask<SshKeyExchangeResult> RunClientAsync(ISshClientKeyExchangeContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);
		ReadOnlyMemory<byte>[] offer = await SshExchangeMessages.ReceiveAsync(context, PUBLIC_KEY, 2, cancellationToken).ConfigureAwait(false);
		(ReadOnlyMemory<byte> hostKey, ReadOnlyMemory<byte> transient) = (offer[0], offer[1]);

		if (!SshKeyEncoding.TryReadRsa(transient.Span, out RSAParameters parameters))
		{
			throw SshExchangeMessages.Failed("The transient key is not an RSA key of 2048 to 16384 bits.");
		}

		byte[] secret = ChooseSecret(context.Random, parameters.Modulus!);

		try
		{
			byte[] encrypted = Encrypt(parameters, secret);
			await context.SendAsync(new SshMessage(SECRET, SshExchangeMessages.Strings(encrypted)), cancellationToken).ConfigureAwait(false);
			ReadOnlyMemory<byte> signature = (await SshExchangeMessages.ReceiveAsync(context, DONE, 1, cancellationToken).ConfigureAwait(false))[0];
			byte[] hash = new byte[Hash.HashLength];
			context.ComputeExchangeHash(SshExchangeMessages.Strings(hostKey, transient, encrypted), secret, hash);

			return new SshKeyExchangeResult { SharedSecret = secret, ExchangeHash = hash, HostKeyBlob = hostKey, HostKeySignature = signature };
		}
		catch
		{
			CryptographicOperations.ZeroMemory(secret);

			throw;
		}
	}

	/// <inheritdoc />
	public async ValueTask<SshKeyExchangeResult> RunServerAsync(ISshServerKeyExchangeContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);
		using RSA key = CreateTransientKey();
		RSAParameters announced = key.ExportParameters(includePrivateParameters: false);
		ReadOnlyMemory<byte> transient = SshKeyEncoding.Rsa(announced).Blob;

		if (context.HostKeyBlob.Span.SequenceEqual(transient.Span))
		{
			throw SshExchangeMessages.Failed("The transient key is the host key.");
		}

		await context.SendAsync(new SshMessage(PUBLIC_KEY, SshExchangeMessages.Strings(context.HostKeyBlob, transient)), cancellationToken).ConfigureAwait(false);
		ReadOnlyMemory<byte> encrypted = (await SshExchangeMessages.ReceiveAsync(context, SECRET, 1, cancellationToken).ConfigureAwait(false))[0];
		byte[] secret = Decrypt(key, encrypted.ToArray(), SecretBits(announced.Modulus!));

		try
		{
			byte[] hash = new byte[Hash.HashLength];
			context.ComputeExchangeHash(SshExchangeMessages.Strings(context.HostKeyBlob, transient, encrypted), secret, hash);
			ReadOnlyMemory<byte> signature = await context.SignExchangeHashAsync(hash, cancellationToken).ConfigureAwait(false);
			await context.SendAsync(new SshMessage(DONE, SshExchangeMessages.Strings(signature)), cancellationToken).ConfigureAwait(false);

			return new SshKeyExchangeResult { SharedSecret = secret, ExchangeHash = hash };
		}
		catch
		{
			CryptographicOperations.ZeroMemory(secret);

			throw;
		}
	}

	/// <summary>Checks, before the server starts, that the source gives usable keys and none of the host keys.</summary>
	/// <param name="hostKeys">The signers of the server.</param>
	/// <exception cref="ArgumentException">Thrown when it does not.</exception>
	internal void CheckTransientKeys(IEnumerable<ISshSigner> hostKeys)
	{
		// Without a source every exchange makes a key that nothing else holds.
		if (TransientKeySource is null)
		{
			return;
		}

		ReadOnlyMemory<byte> transient;

		try
		{
			using RSA key = CreateTransientKey();
			transient = SshKeyEncoding.Rsa(key.ExportParameters(includePrivateParameters: false)).Blob;
		}
		catch (Exception exception) when (exception is CryptographicException or SshException)
		{
			throw new ArgumentException("The source of transient keys gives no RSA private key of at least 2048 bits.", exception);
		}

		if (hostKeys.Any(signer => signer.PublicKey.Blob.Span.SequenceEqual(transient.Span)))
		{
			throw new ArgumentException("A transient key of rsa2048-sha256 cannot also be a host key.");
		}
	}

	// RFC 4432 section 4: 0 <= K < 2^(KLEN - 2 * HLEN - 49), with KLEN the length of the modulus in bits.
	private int SecretBits(ReadOnlySpan<byte> modulus) => BitLength(modulus) - (2 * Hash.HashLength * 8) - 49;

	// The bits of an unsigned big-endian number without leading zero bytes; 0 for no bytes.
	private static int BitLength(ReadOnlySpan<byte> value) =>
		value.IsEmpty ? 0 : (value.Length * 8) - byte.LeadingZeroCount(value[0]);

	private byte[] ChooseSecret(ISshRandom random, ReadOnlySpan<byte> modulus)
	{
		int bits = SecretBits(modulus);
		byte[] secret = new byte[(bits + 7) / 8];
		random.Fill(secret);
		secret[0] &= (byte)(0xff >> ((secret.Length * 8) - bits));

		return secret;
	}

	// What is encrypted is the secret as an mpint.
	private static byte[] Encrypt(RSAParameters parameters, ReadOnlySpan<byte> secret)
	{
		byte[] encoded = SshExchangeKeys.EncodeSecret(secret, SshSharedSecretEncoding.Mpint);

		try
		{
			using RSA rsa = RSA.Create(parameters);

			return rsa.Encrypt(encoded, RSAEncryptionPadding.OaepSHA256);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(encoded);
		}
	}

	// One failure for every cause, so that the peer learns nothing from which check refused.
	private static byte[] Decrypt(RSA key, byte[] encrypted, int bits)
	{
		byte[] plain = [];

		try
		{
			plain = key.Decrypt(encrypted, RSAEncryptionPadding.OaepSHA256);

			return ReadSecret(plain, bits) ?? throw SshExchangeMessages.Failed(DECRYPTION_FAILED);
		}
		catch (CryptographicException exception)
		{
			throw SshExchangeMessages.Failed(DECRYPTION_FAILED, exception);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(plain);
		}
	}

	// The bytes of a minimal, non-negative mpint below 2^bits that fills the whole text; null for anything else. Read by
	// hand, so that the secret is not copied into a number that cannot be erased.
	private static byte[]? ReadSecret(ReadOnlySpan<byte> plain, int bits)
	{
		if (plain.Length < sizeof(uint) || BinaryPrimitives.ReadUInt32BigEndian(plain) != (uint)(plain.Length - sizeof(uint)))
		{
			return null;
		}

		ReadOnlySpan<byte> value = plain[sizeof(uint)..];

		if (!value.IsEmpty && ((value[0] & 0x80) != 0 || (value[0] == 0 && (value.Length == 1 || (value[1] & 0x80) == 0))))
		{
			return null;
		}

		return BitLength(value.TrimStart((byte)0)) <= bits ? value.ToArray() : null;
	}

	private RSA CreateTransientKey()
	{
		if (TransientKeySource is null)
		{
			return RSA.Create(TRANSIENT_KEY_BITS);
		}

		byte[] encoded = TransientKeySource();
		RSA? key = RSA.Create();

		try
		{
			key.ImportPkcs8PrivateKey(encoded, out _);

			if (key.KeySize < TRANSIENT_KEY_BITS)
			{
				throw SshExchangeMessages.Failed("The transient key has fewer than 2048 bits.");
			}

			RSA usable = key;
			key = null;

			return usable;
		}
		finally
		{
			CryptographicOperations.ZeroMemory(encoded);
			key?.Dispose();
		}
	}
}
