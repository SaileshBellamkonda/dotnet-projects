// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Agreement;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Math;
using Org.BouncyCastle.Security;

namespace GoldBull.Ssh.BouncyCastleAlgorithms;

/// <summary>
/// <c>diffie-hellman-group14-sha256</c>: RFC 8268 section 3, with the messages of RFC 4253 section 8 and the 2048-bit
/// group of RFC 3526.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 8268 section 3; RFC 4253 section 8.
/// </para>
/// </remarks>
internal sealed class Group14Sha256KeyExchange : ISshKeyExchangeAlgorithm
{
	private const byte InitMessage = 30;
	private const byte ReplyMessage = 31;

	/// <inheritdoc/>
	public string Name => "diffie-hellman-group14-sha256";

	/// <inheritdoc/>
	public ISshHash Hash { get; } = new Sha256Hash();

	/// <inheritdoc/>
	public SshSharedSecretEncoding SharedSecretEncoding => SshSharedSecretEncoding.Mpint;

	/// <inheritdoc/>
	public SshServerProof ServerProof => SshServerProof.HostSignature;

	/// <inheritdoc/>
	public SshHostKeyCapabilities RequiredHostKeyCapabilities => SshHostKeyCapabilities.Signature;

	/// <inheritdoc/>
	public int SecurityStrength => 112;

	/// <inheritdoc/>
	public IReadOnlyList<SshMessageDeclaration> Messages { get; } =
	[
		new(InitMessage, SentByServer: false, MaximumCount: 1),
		new(ReplyMessage, SentByServer: true, MaximumCount: 1),
	];

	/// <inheritdoc/>
	public async ValueTask<SshKeyExchangeResult> RunClientAsync(ISshClientKeyExchangeContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		AsymmetricCipherKeyPair pair = GenerateKeyPair(context.Random);
		byte[] e = ((DHPublicKeyParameters)pair.Public).Y.ToByteArray();
		await context.SendAsync(new SshMessage(InitMessage, SshData.Encode(e)), cancellationToken).ConfigureAwait(false);

		SshMessage reply = await context.ReceiveAsync(cancellationToken).ConfigureAwait(false);
		ReadReply(reply, out byte[] hostKey, out byte[] f, out byte[] signature);

		byte[] secret = Agree(pair.Private, f);
		byte[] exchangeHash = new byte[Hash.HashLength];
		context.ComputeExchangeHash([.. SshData.Encode(hostKey), .. SshData.Encode(e, f)], secret, exchangeHash);
		return new SshKeyExchangeResult
		{
			SharedSecret = secret,
			ExchangeHash = exchangeHash,
			HostKeyBlob = hostKey,
			HostKeySignature = signature,
		};
	}

	/// <inheritdoc/>
	public async ValueTask<SshKeyExchangeResult> RunServerAsync(ISshServerKeyExchangeContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		SshMessage init = await context.ReceiveAsync(cancellationToken).ConfigureAwait(false);
		byte[] e = ReadInit(init);

		AsymmetricCipherKeyPair pair = GenerateKeyPair(context.Random);
		byte[] f = ((DHPublicKeyParameters)pair.Public).Y.ToByteArray();
		byte[] secret = Agree(pair.Private, e);
		byte[] exchangeHash = new byte[Hash.HashLength];
		context.ComputeExchangeHash(SshData.Encode(context.HostKeyBlob, e, f), secret, exchangeHash);

		ReadOnlyMemory<byte> signature = await context.SignExchangeHashAsync(exchangeHash, cancellationToken).ConfigureAwait(false);
		byte[] reply = SshData.Encode(context.HostKeyBlob, f, signature);
		await context.SendAsync(new SshMessage(ReplyMessage, reply), cancellationToken).ConfigureAwait(false);
		return new SshKeyExchangeResult { SharedSecret = secret, ExchangeHash = exchangeHash };
	}

	private static byte[] ReadInit(SshMessage message)
	{
		ReadOnlySpan<byte> body = message.Body.Span;
		byte[] e = SshData.ReadRequired(ref body);
		return body.IsEmpty ? e : throw SshData.KeyExchangeFailed("The message is longer than its fields.");
	}

	private static void ReadReply(SshMessage message, out byte[] hostKey, out byte[] f, out byte[] signature)
	{
		ReadOnlySpan<byte> body = message.Body.Span;
		hostKey = SshData.ReadRequired(ref body);
		f = SshData.ReadRequired(ref body);
		signature = SshData.ReadRequired(ref body);
		if (!body.IsEmpty)
		{
			throw SshData.KeyExchangeFailed("The message is longer than its fields.");
		}
	}

	// The value is the content of an mpint: two's complement, big-endian, without unneeded leading bytes.
	private static byte[] Agree(AsymmetricKeyParameter privateKey, byte[] peerValue)
	{
		BigInteger value = peerValue.Length == 0 ? BigInteger.Zero : new BigInteger(peerValue);
		DHParameters group = ((DHPrivateKeyParameters)privateKey).Parameters;

		// RFC 8268 section 4: 1 < value < p - 1.
		if (!peerValue.AsSpan().SequenceEqual(value.ToByteArray())
			|| value.CompareTo(BigInteger.One) <= 0
			|| value.CompareTo(group.P.Subtract(BigInteger.One)) >= 0)
		{
			throw SshData.KeyExchangeFailed("The peer's public value is not acceptable.");
		}

		DHBasicAgreement agreement = new();
		agreement.Init(privateKey);
		return agreement.CalculateAgreement(new DHPublicKeyParameters(value, group)).ToByteArrayUnsigned();
	}

	private static AsymmetricCipherKeyPair GenerateKeyPair(ISshRandom random)
	{
		DHKeyPairGenerator generator = new();
		generator.Init(new DHKeyGenerationParameters(new SecureRandom(new ConnectionRandomGenerator(random)), DHStandardGroups.rfc3526_2048));
		return generator.GenerateKeyPair();
	}
}
