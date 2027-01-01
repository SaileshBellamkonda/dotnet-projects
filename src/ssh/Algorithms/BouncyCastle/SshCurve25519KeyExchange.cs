// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Algorithms;

using Org.BouncyCastle.Crypto.Agreement;
using Org.BouncyCastle.Crypto.Parameters;

namespace GoldBull.Ssh.Algorithms.BouncyCastle;

/// <summary>
/// <c>curve25519-sha256</c>: RFC 8731 section 3, with the messages of RFC 5656 section 4 and X25519 of RFC 7748.
/// </summary>
/// <param name="name">The name, the registered one or the earlier one.</param>
/// <remarks>
/// <para>
/// Specification: RFC 8731 sections 1 and 3; RFC 5656 section 4; RFC 7748 section 5.
/// </para>
/// </remarks>
internal sealed class SshCurve25519KeyExchange(string name) : ISshKeyExchangeAlgorithm
{
	private const byte INIT_MESSAGE = 30;
	private const byte REPLY_MESSAGE = 31;
	private const int KEY_SIZE = 32;

	/// <summary>Gets <c>curve25519-sha256</c>.</summary>
	/// <value>The method under its registered name.</value>
	public static SshCurve25519KeyExchange Registered { get; } = new(SshBouncyCastleAlgorithmNames.CURVE25519_SHA256);

	/// <summary>Gets <c>curve25519-sha256@libssh.org</c>.</summary>
	/// <value>The method under its earlier name.</value>
	public static SshCurve25519KeyExchange Earlier { get; } = new(SshBouncyCastleAlgorithmNames.CURVE25519_SHA256_EARLIER);

	/// <inheritdoc/>
	public string Name => name;

	/// <inheritdoc/>
	public ISshHash Hash => SshSha2Hash.Sha256;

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
		new(INIT_MESSAGE, SentByServer: false, MaximumCount: 1),
		new(REPLY_MESSAGE, SentByServer: true, MaximumCount: 1),
	];

	/// <inheritdoc/>
	public async ValueTask<SshKeyExchangeResult> RunClientAsync(ISshClientKeyExchangeContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		X25519PrivateKeyParameters privateKey = GeneratePrivateKey(context.Random);
		byte[] clientPublic = privateKey.GeneratePublicKey().GetEncoded();
		await context.SendAsync(new SshMessage(INIT_MESSAGE, SshExchangeData.Strings(clientPublic)), cancellationToken).ConfigureAwait(false);

		SshMessage reply = await context.ReceiveAsync(cancellationToken).ConfigureAwait(false);
		ReadReply(reply, out byte[] hostKey, out byte[] serverPublic, out byte[] signature);

		byte[] secret = Agree(privateKey, serverPublic);
		byte[] exchangeHash = new byte[Hash.HashLength];
		context.ComputeExchangeHash(SshExchangeData.Strings(hostKey, clientPublic, serverPublic), secret, exchangeHash);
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
		context.ComputeExchangeHash(SshExchangeData.Strings(context.HostKeyBlob, clientPublic, serverPublic), secret, exchangeHash);

		ReadOnlyMemory<byte> signature = await context.SignExchangeHashAsync(exchangeHash, cancellationToken).ConfigureAwait(false);
		byte[] reply = SshExchangeData.Strings(context.HostKeyBlob, serverPublic, signature);
		await context.SendAsync(new SshMessage(REPLY_MESSAGE, reply), cancellationToken).ConfigureAwait(false);
		return new SshKeyExchangeResult { SharedSecret = secret, ExchangeHash = exchangeHash };
	}

	// Any 32 bytes are a private key: X25519 clamps them when it uses them (RFC 7748 section 5).
	private static X25519PrivateKeyParameters GeneratePrivateKey(ISshRandom random)
	{
		byte[] bytes = new byte[KEY_SIZE];
		random.Fill(bytes);
		X25519PrivateKeyParameters privateKey = new(bytes, 0);
		CryptographicOperations.ZeroMemory(bytes);
		return privateKey;
	}

	private static byte[] ReadInit(SshMessage message)
	{
		ReadOnlySpan<byte> body = SshExchangeData.Body(message, INIT_MESSAGE);
		byte[] clientPublic = SshExchangeData.ReadString(ref body);
		SshExchangeData.RequireEnd(body);
		return clientPublic;
	}

	private static void ReadReply(SshMessage message, out byte[] hostKey, out byte[] serverPublic, out byte[] signature)
	{
		ReadOnlySpan<byte> body = SshExchangeData.Body(message, REPLY_MESSAGE);
		hostKey = SshExchangeData.ReadString(ref body);
		serverPublic = SshExchangeData.ReadString(ref body);
		signature = SshExchangeData.ReadString(ref body);
		SshExchangeData.RequireEnd(body);
	}

	private static byte[] Agree(X25519PrivateKeyParameters privateKey, byte[] peerPublic)
	{
		if (peerPublic.Length != KEY_SIZE)
		{
			throw SshExchangeData.Failed("The peer's public key does not have 32 bytes.");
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
			throw SshExchangeData.Failed("The shared secret is not acceptable.", exception);
		}

		return secret;
	}
}
