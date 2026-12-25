// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>
/// A method a consumer could plug in: the server sends first, there are two round trips, two nonces go into H, it uses
/// SHA-384 and it encodes K as a string. Its message numbers are those of RFC 4253 section 8.
/// </summary>
internal sealed class ServerFirstKeyExchange(string name) : ISshKeyExchangeAlgorithm
{
	private static readonly byte[] _secret = [.. Enumerable.Repeat((byte)0x2d, 32)];
	private static readonly byte[] _serverNonce = "server nonce"u8.ToArray();
	private static readonly byte[] _clientNonce = "client nonce"u8.ToArray();

	public string Name => name;

	public ISshHash Hash { get; } = ToyHash.Sha384;

	public SshSharedSecretEncoding SharedSecretEncoding => SshSharedSecretEncoding.ByteString;

	public SshServerProof ServerProof => SshServerProof.HostSignature;

	public SshHostKeyCapabilities RequiredHostKeyCapabilities => SshHostKeyCapabilities.Signature;

	public int SecurityStrength => 128;

	public IReadOnlyList<SshMessageDeclaration> Messages { get; } =
	[
		new(30, SentByServer: true, MaximumCount: 1),
		new(31, SentByServer: false, MaximumCount: 1),
		new(32, SentByServer: true, MaximumCount: 1),
		new(33, SentByServer: false, MaximumCount: 1),
	];

	public async ValueTask<SshKeyExchangeResult> RunClientAsync(ISshClientKeyExchangeContext context, CancellationToken cancellationToken = default)
	{
		await context.ReceiveAsync(cancellationToken);
		await context.SendAsync(new SshMessage(31, _clientNonce), cancellationToken);
		PeerDataReader reply = new((await context.ReceiveAsync(cancellationToken)).Body);
		ReadOnlyMemory<byte> hostKey = reply.ReadString().ToArray();
		ReadOnlyMemory<byte> signature = reply.ReadString().ToArray();
		await context.SendAsync(new SshMessage(33, default), cancellationToken);

		return Result(context, hostKey, signature);
	}

	public async ValueTask<SshKeyExchangeResult> RunServerAsync(ISshServerKeyExchangeContext context, CancellationToken cancellationToken = default)
	{
		await context.SendAsync(new SshMessage(30, _serverNonce), cancellationToken);
		await context.ReceiveAsync(cancellationToken);
		ReadOnlyMemory<byte> signature = await context.SignExchangeHashAsync(ExchangeHash(context, context.HostKeyBlob), cancellationToken);
		byte[] reply = new PeerDataWriter().WriteString(context.HostKeyBlob.Span).WriteString(signature.Span).ToArray();
		await context.SendAsync(new SshMessage(32, reply), cancellationToken);
		await context.ReceiveAsync(cancellationToken);

		return Result(context, context.HostKeyBlob, signature);
	}

	private byte[] ExchangeHash(ISshKeyExchangeContext context, ReadOnlyMemory<byte> hostKey)
	{
		byte[] fields = new PeerDataWriter().WriteString(hostKey.Span).WriteString(_serverNonce).WriteString(_clientNonce).ToArray();
		byte[] hash = new byte[Hash.HashLength];
		context.ComputeExchangeHash(fields, _secret, hash);

		return hash;
	}

	private SshKeyExchangeResult Result(ISshKeyExchangeContext context, ReadOnlyMemory<byte> hostKey, ReadOnlyMemory<byte> signature) =>
		new()
		{
			SharedSecret = _secret.ToArray(),
			ExchangeHash = ExchangeHash(context, hostKey),
			HostKeyBlob = hostKey,
			HostKeySignature = signature,
		};
}
