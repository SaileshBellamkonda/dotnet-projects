// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Ssh.Server.Policy.Doubles;

/// <summary>
/// A method a consumer could plug in, in which the client sends as many messages of a given size as the test asks for
/// before the server answers. Its secret is fixed, so it protects nothing.
/// </summary>
internal sealed class ChattyKeyExchange(int messages, int size) : ISshKeyExchangeAlgorithm
{
	private const string NAME = "chatty@tests.invalid";

	private static readonly byte[] _secret = [.. Enumerable.Repeat((byte)0x2d, 32)];

	private int _serverRuns;

	public string Name => NAME;

	/// <summary>Gets how often a server has started the method.</summary>
	public int ServerRuns => Volatile.Read(ref _serverRuns);

	public ISshHash Hash { get; } = new Sha256();

	public SshSharedSecretEncoding SharedSecretEncoding => SshSharedSecretEncoding.ByteString;

	public SshServerProof ServerProof => SshServerProof.HostSignature;

	public SshHostKeyCapabilities RequiredHostKeyCapabilities => SshHostKeyCapabilities.Signature;

	public int SecurityStrength => 128;

	public IReadOnlyList<SshMessageDeclaration> Messages { get; } =
	[
		new(31, SentByServer: false, MaximumCount: messages),
		new(32, SentByServer: true, MaximumCount: 1),
	];

	/// <summary>Registers the method and makes it the only one offered.</summary>
	public void Only(ISshAlgorithmsBuilder algorithms) => algorithms
		.AddKeyExchange(PolicyServer.OWNER, this)
		.UpdateAlgorithmOrder(PolicyServer.OWNER, SshAlgorithmCategory.KeyExchange, static _ => [NAME]);

	public async ValueTask<SshKeyExchangeResult> RunClientAsync(ISshClientKeyExchangeContext context, CancellationToken cancellationToken = default)
	{
		for (int index = 0; index < messages; index++)
		{
			await context.SendAsync(new SshMessage(31, new byte[size - 1]), cancellationToken);
		}

		PeerDataReader reply = new((await context.ReceiveAsync(cancellationToken)).Body);
		ReadOnlyMemory<byte> hostKey = reply.ReadString().ToArray();
		ReadOnlyMemory<byte> signature = reply.ReadString().ToArray();

		return Result(context, hostKey, signature);
	}

	public async ValueTask<SshKeyExchangeResult> RunServerAsync(ISshServerKeyExchangeContext context, CancellationToken cancellationToken = default)
	{
		Interlocked.Increment(ref _serverRuns);

		for (int index = 0; index < messages; index++)
		{
			await context.ReceiveAsync(cancellationToken);
		}

		ReadOnlyMemory<byte> signature = await context.SignExchangeHashAsync(ExchangeHash(context, context.HostKeyBlob), cancellationToken);
		byte[] reply = new PeerDataWriter().WriteString(context.HostKeyBlob.Span).WriteString(signature.Span).ToArray();
		await context.SendAsync(new SshMessage(32, reply), cancellationToken);

		return Result(context, context.HostKeyBlob, signature);
	}

	private byte[] ExchangeHash(ISshKeyExchangeContext context, ReadOnlyMemory<byte> hostKey)
	{
		byte[] hash = new byte[Hash.HashLength];
		context.ComputeExchangeHash(new PeerDataWriter().WriteString(hostKey.Span).ToArray(), _secret, hash);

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

	private sealed class Sha256 : ISshHash
	{
		public int HashLength => SHA256.HashSizeInBytes;

		public void ComputeHash(ReadOnlySpan<byte> data, Span<byte> destination) => SHA256.HashData(data, destination);

		public ISshIncrementalHash CreateIncremental() => new Incremental();

		private sealed class Incremental : ISshIncrementalHash
		{
			private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

			public void Append(ReadOnlySpan<byte> data) => _hash.AppendData(data);

			public void GetHashAndReset(Span<byte> destination) => _hash.GetHashAndReset(destination);

			public void Dispose() => _hash.Dispose();
		}
	}
}
