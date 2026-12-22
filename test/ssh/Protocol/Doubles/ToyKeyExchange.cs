// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>
/// A key exchange method without secrets, shaped like ECDH: message 30 carries the client's value, message 31 the host
/// key, the server's value and the signature. With two rounds, 32 and 33 follow. The shared secret is a constant.
/// </summary>
internal sealed class ToyKeyExchange(string name, int rounds = 1) : ISshKeyExchangeAlgorithm
{
	public const byte CLIENT_MESSAGE = 30;
	public const byte SERVER_MESSAGE = 31;

	public static ReadOnlyMemory<byte> ClientValue { get; } = "c"u8.ToArray();

	public static ReadOnlyMemory<byte> ServerValue { get; } = "s"u8.ToArray();

	public static ReadOnlyMemory<byte> SharedSecret { get; } = "toy shared secret"u8.ToArray();

	public string Name => name;

	public ISshHash Hash { get; init; } = ToyHash.Sha256;

	public SshSharedSecretEncoding SharedSecretEncoding => SshSharedSecretEncoding.ByteString;

	public SshServerProof ServerProof => SshServerProof.HostSignature;

	public SshHostKeyCapabilities RequiredHostKeyCapabilities { get; init; } = SshHostKeyCapabilities.Signature;

	public int SecurityStrength => 128;

	public IReadOnlyList<SshMessageDeclaration> Messages { get; init; } =
		[.. Enumerable.Range(0, rounds * 2).Select(static index => new SshMessageDeclaration((byte)(CLIENT_MESSAGE + index), index % 2 == 1, 1))];

	public async ValueTask<SshKeyExchangeResult> RunClientAsync(ISshClientKeyExchangeContext context, CancellationToken cancellationToken = default)
	{
		await context.SendAsync(new SshMessage(CLIENT_MESSAGE, new PeerDataWriter().WriteString(ClientValue.Span).ToArray()), cancellationToken);
		SshMessage reply = await context.ReceiveAsync(cancellationToken);
		PeerDataReader body = new(reply.Body);
		ReadOnlyMemory<byte> hostKey = body.ReadString().ToArray();
		body.ReadString();
		ReadOnlyMemory<byte> signature = body.ReadString().ToArray();

		for (int round = 1; round < rounds; round++)
		{
			await context.SendAsync(new SshMessage((byte)(CLIENT_MESSAGE + (2 * round)), default), cancellationToken);
			await context.ReceiveAsync(cancellationToken);
		}

		return Result(context, hostKey, signature);
	}

	public async ValueTask<SshKeyExchangeResult> RunServerAsync(ISshServerKeyExchangeContext context, CancellationToken cancellationToken = default)
	{
		await context.ReceiveAsync(cancellationToken);
		byte[] hash = ExchangeHash(context, context.HostKeyBlob);
		ReadOnlyMemory<byte> signature = await context.SignExchangeHashAsync(hash, cancellationToken);
		byte[] reply = new PeerDataWriter().WriteString(context.HostKeyBlob.Span).WriteString(ServerValue.Span).WriteString(signature.Span).ToArray();
		await context.SendAsync(new SshMessage(SERVER_MESSAGE, reply), cancellationToken);

		for (int round = 1; round < rounds; round++)
		{
			await context.ReceiveAsync(cancellationToken);
			await context.SendAsync(new SshMessage((byte)(SERVER_MESSAGE + (2 * round)), default), cancellationToken);
		}

		return Result(context, context.HostKeyBlob, signature);
	}

	private byte[] ExchangeHash(ISshKeyExchangeContext context, ReadOnlyMemory<byte> hostKey)
	{
		byte[] fields = new PeerDataWriter().WriteString(hostKey.Span).WriteString(ClientValue.Span).WriteString(ServerValue.Span).ToArray();
		byte[] hash = new byte[Hash.HashLength];
		context.ComputeExchangeHash(fields, SharedSecret.Span, hash);

		return hash;
	}

	private SshKeyExchangeResult Result(ISshKeyExchangeContext context, ReadOnlyMemory<byte> hostKey, ReadOnlyMemory<byte> signature) =>
		new()
		{
			SharedSecret = SharedSecret.ToArray(),
			ExchangeHash = ExchangeHash(context, hostKey),
			HostKeyBlob = hostKey,
			HostKeySignature = signature,
		};
}
