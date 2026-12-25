// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using Org.BouncyCastle.Crypto.Agreement;
using Org.BouncyCastle.Crypto.Parameters;

namespace GoldBull.Ssh.BouncyCastleAlgorithms;

/// <summary>
/// <c>curve25519-sha256</c>: RFC 8731 section 3, with the messages of RFC 5656 section 4 and X25519 of RFC 7748.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 8731 section 3; RFC 5656 section 4; RFC 7748 section 5.
/// </para>
/// </remarks>
internal sealed class Curve25519Sha256KeyExchange : ISshKeyExchangeAlgorithm
{
	private const byte InitMessage = 30;
	private const byte ReplyMessage = 31;
	private const int KeySize = 32;

	/// <inheritdoc/>
	public string Name => "curve25519-sha256";

	/// <inheritdoc/>
	public ISshHash Hash { get; } = new Sha256Hash();

	/// <inheritdoc/>
	public SshSharedSecretEncoding SharedSecretEncoding => SshSharedSecretEncoding.Mpint;

	/// <inheritdoc/>
	public SshServerProof ServerProof => SshServerProof.HostSignature;

	/// <inheritdoc/>
	public SshHostKeyCapabilities RequiredHostKeyCapabilities => SshHostKeyCapabilities.Signature;

	/// <inheritdoc/>
	public int SecurityStrength => 128;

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

		X25519PrivateKeyParameters privateKey = GeneratePrivateKey(context.Random);
		byte[] clientPublic = privateKey.GeneratePublicKey().GetEncoded();
		await context.SendAsync(new SshMessage(InitMessage, SshData.Encode(clientPublic)), cancellationToken).ConfigureAwait(false);

		SshMessage reply = await context.ReceiveAsync(cancellationToken).ConfigureAwait(false);
		ReadReply(reply, out byte[] hostKey, out byte[] serverPublic, out byte[] signature);

		byte[] secret = Agree(privateKey, serverPublic);
		byte[] exchangeHash = new byte[Hash.HashLength];
		context.ComputeExchangeHash(SshData.Encode(hostKey, clientPublic, serverPublic), secret, exchangeHash);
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
		byte[] clientPublic = ReadInit(init);

		X25519PrivateKeyParameters privateKey = GeneratePrivateKey(context.Random);
		byte[] serverPublic = privateKey.GeneratePublicKey().GetEncoded();
		byte[] secret = Agree(privateKey, clientPublic);
		byte[] exchangeHash = new byte[Hash.HashLength];
		context.ComputeExchangeHash(SshData.Encode(context.HostKeyBlob, clientPublic, serverPublic), secret, exchangeHash);

		ReadOnlyMemory<byte> signature = await context.SignExchangeHashAsync(exchangeHash, cancellationToken).ConfigureAwait(false);
		byte[] reply = SshData.Encode(context.HostKeyBlob, serverPublic, signature);
		await context.SendAsync(new SshMessage(ReplyMessage, reply), cancellationToken).ConfigureAwait(false);
		return new SshKeyExchangeResult { SharedSecret = secret, ExchangeHash = exchangeHash };
	}

	// Any 32 bytes are a private key: X25519 clamps them when it uses them (RFC 7748 section 5).
	private static X25519PrivateKeyParameters GeneratePrivateKey(ISshRandom random)
	{
		byte[] bytes = new byte[KeySize];
		random.Fill(bytes);
		X25519PrivateKeyParameters privateKey = new(bytes, 0);
		CryptographicOperations.ZeroMemory(bytes);
		return privateKey;
	}

	private static byte[] ReadInit(SshMessage message)
	{
		ReadOnlySpan<byte> body = message.Body.Span;
		byte[] clientPublic = SshData.ReadRequired(ref body);
		return body.IsEmpty ? clientPublic : throw SshData.KeyExchangeFailed("The message is longer than its fields.");
	}

	private static void ReadReply(SshMessage message, out byte[] hostKey, out byte[] serverPublic, out byte[] signature)
	{
		ReadOnlySpan<byte> body = message.Body.Span;
		hostKey = SshData.ReadRequired(ref body);
		serverPublic = SshData.ReadRequired(ref body);
		signature = SshData.ReadRequired(ref body);
		if (!body.IsEmpty)
		{
			throw SshData.KeyExchangeFailed("The message is longer than its fields.");
		}
	}

	private static byte[] Agree(X25519PrivateKeyParameters privateKey, byte[] peerPublic)
	{
		if (peerPublic.Length != KeySize)
		{
			throw SshData.KeyExchangeFailed("The peer's public key does not have 32 bytes.");
		}

		X25519Agreement agreement = new();
		agreement.Init(privateKey);
		byte[] secret = new byte[agreement.AgreementSize];
		try
		{
			agreement.CalculateAgreement(new X25519PublicKeyParameters(peerPublic), secret, 0);
		}
		catch (InvalidOperationException exception)
		{
			// BouncyCastle refuses the all-zero result that RFC 8731 section 3 requires to abort on.
			throw SshData.KeyExchangeFailed("The shared secret is not acceptable.", exception);
		}

		return secret;
	}
}
