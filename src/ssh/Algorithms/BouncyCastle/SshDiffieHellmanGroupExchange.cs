// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Collections.Immutable;

using GoldBull.Ssh.Protocol.Algorithms;

using Org.BouncyCastle.Crypto.Agreement;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Math;

namespace GoldBull.Ssh.Algorithms.BouncyCastle;

/// <summary>
/// Diffie-Hellman group exchange: the client names the size it wants and the server answers with a group of RFC 3526.
/// </summary>
/// <remarks>
/// <para>
/// The sizes are 2048 to 8192 bits on both sides, as RFC 8270 raises the minimum of RFC 4419 section 3. The client
/// asks for 3072 bits. The old request of RFC 4419 section 5 is not supported.
/// </para>
/// <para>
/// A client checks the size of the group of the server, that its modulus is odd and that its generator is above 1 and
/// below p - 1. It does not test the modulus for primality; the server is authenticated by its signature over the
/// group.
/// </para>
/// <para>
/// Specification: RFC 4419 sections 3, 4 and 5; RFC 8270 section 3; RFC 8268 section 4; RFC 3526 sections 3 to 7.
/// </para>
/// </remarks>
internal sealed class SshDiffieHellmanGroupExchange : ISshKeyExchangeAlgorithm
{
	private const byte GROUP_MESSAGE = 31;
	private const byte INIT_MESSAGE = 32;
	private const byte REPLY_MESSAGE = 33;
	private const byte REQUEST_MESSAGE = 34;

	private const int MINIMUM_BITS = 2048;
	private const int PREFERRED_BITS = 3072;
	private const int MAXIMUM_BITS = 8192;

	// Smallest first.
	private static readonly ImmutableArray<DHParameters> _groups =
	[
		DHStandardGroups.rfc3526_2048,
		DHStandardGroups.rfc3526_3072,
		DHStandardGroups.rfc3526_4096,
		DHStandardGroups.rfc3526_6144,
		DHStandardGroups.rfc3526_8192,
	];

	private SshDiffieHellmanGroupExchange(string name, ISshHash hash, int securityStrength)
	{
		Name = name;
		Hash = hash;
		SecurityStrength = securityStrength;
	}

	/// <summary>Gets <c>diffie-hellman-group-exchange-sha256</c>.</summary>
	/// <value>Group exchange with SHA-256.</value>
	public static SshDiffieHellmanGroupExchange Sha256 { get; } =
		new(SshBouncyCastleAlgorithmNames.DIFFIE_HELLMAN_GROUP_EXCHANGE_SHA256, SshSha2Hash.Sha256, 112);

	/// <summary>Gets <c>diffie-hellman-group-exchange-sha1</c>.</summary>
	/// <value>Group exchange with SHA-1.</value>
	public static SshDiffieHellmanGroupExchange Sha1 { get; } =
		new(SshBouncyCastleAlgorithmNames.DIFFIE_HELLMAN_GROUP_EXCHANGE_SHA1, SshSha1Hash.Instance, 80);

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
		new(REQUEST_MESSAGE, SentByServer: false, MaximumCount: 1),
		new(GROUP_MESSAGE, SentByServer: true, MaximumCount: 1),
		new(INIT_MESSAGE, SentByServer: false, MaximumCount: 1),
		new(REPLY_MESSAGE, SentByServer: true, MaximumCount: 1),
	];

	/// <inheritdoc/>
	public async ValueTask<SshKeyExchangeResult> RunClientAsync(ISshClientKeyExchangeContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		ArrayBufferWriter<byte> request = new();
		SshExchangeData.WriteUInt32(request, MINIMUM_BITS);
		SshExchangeData.WriteUInt32(request, PREFERRED_BITS);
		SshExchangeData.WriteUInt32(request, MAXIMUM_BITS);
		await context.SendAsync(new SshMessage(REQUEST_MESSAGE, request.WrittenMemory), cancellationToken).ConfigureAwait(false);

		SshMessage answer = await context.ReceiveAsync(cancellationToken).ConfigureAwait(false);
		DHParameters group = ReadGroup(answer);

		SshDiffieHellman pair = new(group.P, group.G, context.Random);
		ArrayBufferWriter<byte> init = new();
		SshExchangeData.WriteMpint(init, pair.PublicValue);
		await context.SendAsync(new SshMessage(INIT_MESSAGE, init.WrittenMemory), cancellationToken).ConfigureAwait(false);

		SshMessage reply = await context.ReceiveAsync(cancellationToken).ConfigureAwait(false);
		ReadReply(reply, group, out byte[] hostKey, out BigInteger serverValue, out byte[] signature);

		byte[] secret = pair.Agree(serverValue);
		byte[] exchangeHash = new byte[Hash.HashLength];
		context.ComputeExchangeHash(
			ExchangeFields(hostKey, new Sizes(MINIMUM_BITS, PREFERRED_BITS, MAXIMUM_BITS), group, pair.PublicValue, serverValue),
			secret,
			exchangeHash);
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

		SshMessage request = await context.ReceiveAsync(cancellationToken).ConfigureAwait(false);
		Sizes sizes = ReadRequest(request);
		DHParameters group = Choose(sizes);

		ArrayBufferWriter<byte> answer = new();
		SshExchangeData.WriteMpint(answer, group.P);
		SshExchangeData.WriteMpint(answer, group.G);
		await context.SendAsync(new SshMessage(GROUP_MESSAGE, answer.WrittenMemory), cancellationToken).ConfigureAwait(false);

		SshMessage init = await context.ReceiveAsync(cancellationToken).ConfigureAwait(false);
		BigInteger clientValue = ReadInit(init, group);

		SshDiffieHellman pair = new(group.P, group.G, context.Random);
		byte[] secret = pair.Agree(clientValue);
		byte[] exchangeHash = new byte[Hash.HashLength];
		context.ComputeExchangeHash(
			ExchangeFields(context.HostKeyBlob.Span, sizes, group, clientValue, pair.PublicValue),
			secret,
			exchangeHash);

		ReadOnlyMemory<byte> signature = await context.SignExchangeHashAsync(exchangeHash, cancellationToken).ConfigureAwait(false);
		ArrayBufferWriter<byte> reply = new();
		SshExchangeData.WriteString(reply, context.HostKeyBlob.Span);
		SshExchangeData.WriteMpint(reply, pair.PublicValue);
		SshExchangeData.WriteString(reply, signature.Span);
		await context.SendAsync(new SshMessage(REPLY_MESSAGE, reply.WrittenMemory), cancellationToken).ConfigureAwait(false);
		return new SshKeyExchangeResult { SharedSecret = secret, ExchangeHash = exchangeHash };
	}

	// The smallest group of at least the preferred size, else the largest, within the bounds of both sides.
	private static DHParameters Choose(Sizes sizes)
	{
		uint lowest = Math.Max(sizes.Minimum, MINIMUM_BITS);
		uint highest = Math.Min(sizes.Maximum, MAXIMUM_BITS);
		DHParameters? chosen = null;
		foreach (DHParameters group in _groups)
		{
			uint bits = (uint)group.P.BitLength;
			if (bits < lowest || bits > highest)
			{
				continue;
			}

			chosen = group;
			if (bits >= sizes.Preferred)
			{
				break;
			}
		}

		return chosen ?? throw SshExchangeData.Failed("No group has a size the client accepts.");
	}

	// string K_S, uint32 min, n, max, mpint p, g, e, f: the fields of the exchange hash before the shared secret.
	private static ReadOnlySpan<byte> ExchangeFields(ReadOnlySpan<byte> hostKey, Sizes sizes, DHParameters group, BigInteger e, BigInteger f)
	{
		ArrayBufferWriter<byte> fields = new();
		SshExchangeData.WriteString(fields, hostKey);
		SshExchangeData.WriteUInt32(fields, sizes.Minimum);
		SshExchangeData.WriteUInt32(fields, sizes.Preferred);
		SshExchangeData.WriteUInt32(fields, sizes.Maximum);
		SshExchangeData.WriteMpint(fields, group.P);
		SshExchangeData.WriteMpint(fields, group.G);
		SshExchangeData.WriteMpint(fields, e);
		SshExchangeData.WriteMpint(fields, f);
		return fields.WrittenSpan;
	}

	private static Sizes ReadRequest(SshMessage message)
	{
		ReadOnlySpan<byte> body = SshExchangeData.Body(message, REQUEST_MESSAGE);
		uint minimum = SshExchangeData.ReadUInt32(ref body);
		uint preferred = SshExchangeData.ReadUInt32(ref body);
		uint maximum = SshExchangeData.ReadUInt32(ref body);
		SshExchangeData.RequireEnd(body);
		return minimum <= preferred && preferred <= maximum
			? new Sizes(minimum, preferred, maximum)
			: throw SshExchangeData.Failed("The sizes of the group request are not in order.");
	}

	private static DHParameters ReadGroup(SshMessage message)
	{
		ReadOnlySpan<byte> body = SshExchangeData.Body(message, GROUP_MESSAGE);
		BigInteger p = SshExchangeData.ReadMpint(ref body, MAXIMUM_BITS);
		BigInteger g = SshExchangeData.ReadMpint(ref body, MAXIMUM_BITS);
		SshExchangeData.RequireEnd(body);
		if (p.SignValue <= 0 || p.BitLength < MINIMUM_BITS || p.BitLength > MAXIMUM_BITS || !p.TestBit(0))
		{
			throw SshExchangeData.Failed("The group of the server has no acceptable modulus.");
		}

		SshDiffieHellman.RequireInRange(g, p, "The group of the server has no acceptable generator.");
		return new DHParameters(p, g);
	}

	private static BigInteger ReadInit(SshMessage message, DHParameters group)
	{
		ReadOnlySpan<byte> body = SshExchangeData.Body(message, INIT_MESSAGE);
		BigInteger e = SshExchangeData.ReadMpint(ref body, group.P.BitLength);
		SshExchangeData.RequireEnd(body);
		return e;
	}

	private static void ReadReply(SshMessage message, DHParameters group, out byte[] hostKey, out BigInteger f, out byte[] signature)
	{
		ReadOnlySpan<byte> body = SshExchangeData.Body(message, REPLY_MESSAGE);
		hostKey = SshExchangeData.ReadString(ref body);
		f = SshExchangeData.ReadMpint(ref body, group.P.BitLength);
		signature = SshExchangeData.ReadString(ref body);
		SshExchangeData.RequireEnd(body);
	}

	private readonly record struct Sizes(uint Minimum, uint Preferred, uint Maximum);
}
