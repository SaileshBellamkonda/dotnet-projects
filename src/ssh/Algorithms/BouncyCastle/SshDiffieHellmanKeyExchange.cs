// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using GoldBull.Ssh.Protocol.Algorithms;

using Org.BouncyCastle.Crypto.Agreement;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Math;

namespace GoldBull.Ssh.Algorithms.BouncyCastle;

/// <summary>
/// Diffie-Hellman with a fixed group: the messages of RFC 4253 section 8, with the groups of RFC 2409 section 6.2 and
/// RFC 3526.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4253 section 8; RFC 8268 sections 3 and 4; RFC 3526 sections 3, 5 and 7; RFC 2409 section 6.2.
/// </para>
/// </remarks>
internal sealed class SshDiffieHellmanKeyExchange : ISshKeyExchangeAlgorithm
{
	private const byte INIT_MESSAGE = 30;
	private const byte REPLY_MESSAGE = 31;

	private readonly DHParameters _group;

	private SshDiffieHellmanKeyExchange(string name, DHParameters group, ISshHash hash, int securityStrength)
	{
		Name = name;
		_group = group;
		Hash = hash;
		SecurityStrength = securityStrength;
	}

	/// <summary>Gets <c>diffie-hellman-group14-sha256</c>.</summary>
	/// <value>The 2048-bit group with SHA-256.</value>
	public static SshDiffieHellmanKeyExchange Group14Sha256 { get; } = new(
		SshBouncyCastleAlgorithmNames.DIFFIE_HELLMAN_GROUP14_SHA256, DHStandardGroups.rfc3526_2048, SshSha2Hash.Sha256, 112);

	/// <summary>Gets <c>diffie-hellman-group16-sha512</c>.</summary>
	/// <value>The 4096-bit group with SHA-512.</value>
	public static SshDiffieHellmanKeyExchange Group16Sha512 { get; } = new(
		SshBouncyCastleAlgorithmNames.DIFFIE_HELLMAN_GROUP16_SHA512, DHStandardGroups.rfc3526_4096, SshSha2Hash.Sha512, 152);

	/// <summary>Gets <c>diffie-hellman-group18-sha512</c>.</summary>
	/// <value>The 8192-bit group with SHA-512.</value>
	public static SshDiffieHellmanKeyExchange Group18Sha512 { get; } = new(
		SshBouncyCastleAlgorithmNames.DIFFIE_HELLMAN_GROUP18_SHA512, DHStandardGroups.rfc3526_8192, SshSha2Hash.Sha512, 200);

	/// <summary>Gets <c>diffie-hellman-group14-sha1</c>.</summary>
	/// <value>The 2048-bit group with SHA-1.</value>
	public static SshDiffieHellmanKeyExchange Group14Sha1 { get; } = new(
		SshBouncyCastleAlgorithmNames.DIFFIE_HELLMAN_GROUP14_SHA1, DHStandardGroups.rfc3526_2048, SshSha1Hash.Instance, 80);

	/// <summary>Gets <c>diffie-hellman-group1-sha1</c>.</summary>
	/// <value>The 1024-bit group with SHA-1.</value>
	public static SshDiffieHellmanKeyExchange Group1Sha1 { get; } = new(
		SshBouncyCastleAlgorithmNames.DIFFIE_HELLMAN_GROUP1_SHA1, DHStandardGroups.rfc2409_1024, SshSha1Hash.Instance, 80);

	/// <inheritdoc/>
	public string Name { get; }

	/// <inheritdoc/>
	public ISshHash Hash { get; }

	/// <inheritdoc/>
	public SshSharedSecretEncoding SharedSecretEncoding => SshSharedSecretEncoding.Mpint;

	/// <inheritdoc/>
	public SshServerProof ServerProof => SshServerProof.HostSignature;

	/// <inheritdoc/>
	public SshHostKeyCapabilities RequiredHostKeyCapabilities => SshHostKeyCapabilities.Signature;

	/// <inheritdoc/>
	public int SecurityStrength { get; }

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

		SshDiffieHellman pair = new(_group.P, _group.G, context.Random);
		ArrayBufferWriter<byte> init = new();
		SshExchangeData.WriteMpint(init, pair.PublicValue);
		await context.SendAsync(new SshMessage(INIT_MESSAGE, init.WrittenMemory), cancellationToken).ConfigureAwait(false);

		SshMessage reply = await context.ReceiveAsync(cancellationToken).ConfigureAwait(false);
		ReadReply(reply, out byte[] hostKey, out BigInteger serverValue, out byte[] signature);

		byte[] secret = pair.Agree(serverValue);
		byte[] exchangeHash = new byte[Hash.HashLength];
		context.ComputeExchangeHash(ExchangeFields(hostKey, pair.PublicValue, serverValue), secret, exchangeHash);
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
		BigInteger clientValue = ReadInit(init);

		SshDiffieHellman pair = new(_group.P, _group.G, context.Random);
		byte[] secret = pair.Agree(clientValue);
		byte[] exchangeHash = new byte[Hash.HashLength];
		context.ComputeExchangeHash(ExchangeFields(context.HostKeyBlob.Span, clientValue, pair.PublicValue), secret, exchangeHash);

		ReadOnlyMemory<byte> signature = await context.SignExchangeHashAsync(exchangeHash, cancellationToken).ConfigureAwait(false);
		ArrayBufferWriter<byte> reply = new();
		SshExchangeData.WriteString(reply, context.HostKeyBlob.Span);
		SshExchangeData.WriteMpint(reply, pair.PublicValue);
		SshExchangeData.WriteString(reply, signature.Span);
		await context.SendAsync(new SshMessage(REPLY_MESSAGE, reply.WrittenMemory), cancellationToken).ConfigureAwait(false);
		return new SshKeyExchangeResult { SharedSecret = secret, ExchangeHash = exchangeHash };
	}

	// string K_S, mpint e, mpint f: the fields of the exchange hash before the shared secret.
	private static ReadOnlySpan<byte> ExchangeFields(ReadOnlySpan<byte> hostKey, BigInteger e, BigInteger f)
	{
		ArrayBufferWriter<byte> fields = new();
		SshExchangeData.WriteString(fields, hostKey);
		SshExchangeData.WriteMpint(fields, e);
		SshExchangeData.WriteMpint(fields, f);
		return fields.WrittenSpan;
	}

	private BigInteger ReadInit(SshMessage message)
	{
		ReadOnlySpan<byte> body = SshExchangeData.Body(message, INIT_MESSAGE);
		BigInteger e = SshExchangeData.ReadMpint(ref body, _group.P.BitLength);
		SshExchangeData.RequireEnd(body);
		return e;
	}

	private void ReadReply(SshMessage message, out byte[] hostKey, out BigInteger f, out byte[] signature)
	{
		ReadOnlySpan<byte> body = SshExchangeData.Body(message, REPLY_MESSAGE);
		hostKey = SshExchangeData.ReadString(ref body);
		f = SshExchangeData.ReadMpint(ref body, _group.P.BitLength);
		signature = SshExchangeData.ReadString(ref body);
		SshExchangeData.RequireEnd(body);
	}
}
