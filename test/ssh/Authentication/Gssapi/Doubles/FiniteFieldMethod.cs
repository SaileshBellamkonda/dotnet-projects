// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Authentication.Gssapi.Doubles;

/// <summary>
/// A method of a consumer in the finite field form, under a GSS name. It does no Diffie-Hellman: it sends every message
/// number of the form and proves the exchange hash with a context of the mechanism.
/// </summary>
internal sealed class FiniteFieldMethod(string name, ISshGssMechanism mechanism) : ISshKeyExchangeAlgorithm
{
	private const byte INIT = 30;
	private const byte CONTINUE = 31;
	private const byte COMPLETE = 32;
	private const byte HOSTKEY = 33;
	private const byte ERROR = 34;
	private const byte GROUP_REQUEST = 40;
	private const byte GROUP = 41;

	private static readonly byte[] Secret = [.. Enumerable.Repeat((byte)0x2d, 32)];

	public string Name => name;

	public ISshHash Hash { get; } = new Sha256();

	public SshSharedSecretEncoding SharedSecretEncoding => SshSharedSecretEncoding.ByteString;

	public SshServerProof ServerProof => SshServerProof.Method;

	public SshHostKeyCapabilities RequiredHostKeyCapabilities => SshHostKeyCapabilities.None;

	public int SecurityStrength => 128;

	public IReadOnlyList<SshMessageDeclaration> Messages { get; } =
	[
		new(INIT, SentByServer: false, MaximumCount: 1),
		new(CONTINUE, SentByServer: false, MaximumCount: 1),
		new(CONTINUE, SentByServer: true, MaximumCount: 1),
		new(COMPLETE, SentByServer: true, MaximumCount: 1),
		new(HOSTKEY, SentByServer: true, MaximumCount: 1),
		new(ERROR, SentByServer: true, MaximumCount: 1),
		new(GROUP_REQUEST, SentByServer: false, MaximumCount: 1),
		new(GROUP, SentByServer: true, MaximumCount: 1),
	];

	/// <summary>Gets the numbers each side received, the client's first.</summary>
	public ConcurrentQueue<byte> ReceivedByClient { get; } = new();

	public ConcurrentQueue<byte> ReceivedByServer { get; } = new();

	public async ValueTask<SshKeyExchangeResult> RunClientAsync(ISshClientKeyExchangeContext context, CancellationToken cancellationToken = default)
	{
		using ISshGssContext gss = mechanism.CreateClientContext(
			new SshGssClientContextOptions { TargetName = "host@" + context.HostName, RequireMutualAuthentication = true });
		await context.SendAsync(new SshMessage(GROUP_REQUEST, default), cancellationToken);
		await ExpectAsync(context, GROUP, ReceivedByClient, cancellationToken);
		await context.SendAsync(new SshMessage(INIT, Token(gss.ProcessToken([]))), cancellationToken);
		await ExpectAsync(context, HOSTKEY, ReceivedByClient, cancellationToken);
		await ExpectAsync(context, ERROR, ReceivedByClient, cancellationToken);
		SshMessage more = await ExpectAsync(context, CONTINUE, ReceivedByClient, cancellationToken);
		await context.SendAsync(new SshMessage(CONTINUE, Token(gss.ProcessToken(Read(more)))), cancellationToken);
		SshMessage complete = await ExpectAsync(context, COMPLETE, ReceivedByClient, cancellationToken);
		PeerDataReader last = new(complete.Body);
		byte[] code = last.ReadString().ToArray();
		gss.ProcessToken(last.ReadString().Span);
		byte[] hash = ExchangeHash(context);
		Assert.True(gss.VerifyIntegrityCode(hash, code));

		return new SshKeyExchangeResult { SharedSecret = Secret.ToArray(), ExchangeHash = hash };
	}

	public async ValueTask<SshKeyExchangeResult> RunServerAsync(ISshServerKeyExchangeContext context, CancellationToken cancellationToken = default)
	{
		using ISshGssContext gss = mechanism.CreateServerContext();
		await ExpectAsync(context, GROUP_REQUEST, ReceivedByServer, cancellationToken);
		await context.SendAsync(new SshMessage(GROUP, default), cancellationToken);
		SshMessage first = await ExpectAsync(context, INIT, ReceivedByServer, cancellationToken);
		SshGssStep step = gss.ProcessToken(Read(first));
		await context.SendAsync(new SshMessage(HOSTKEY, default), cancellationToken);
		await context.SendAsync(new SshMessage(ERROR, default), cancellationToken);
		await context.SendAsync(new SshMessage(CONTINUE, Token(step)), cancellationToken);
		SshMessage second = await ExpectAsync(context, CONTINUE, ReceivedByServer, cancellationToken);
		SshGssStep final = gss.ProcessToken(Read(second));
		byte[] hash = ExchangeHash(context);
		byte[] code = gss.ComputeIntegrityCode(hash);
		byte[] body = new PeerDataWriter().WriteString(code).WriteString(final.OutputToken.Span).ToArray();
		await context.SendAsync(new SshMessage(COMPLETE, body), cancellationToken);

		return new SshKeyExchangeResult { SharedSecret = Secret.ToArray(), ExchangeHash = hash };
	}

	private static byte[] Token(SshGssStep step) => new PeerDataWriter().WriteString(step.OutputToken.Span).ToArray();

	private static byte[] Read(SshMessage message) => new PeerDataReader(message.Body).ReadString().ToArray();

	private static async Task<SshMessage> ExpectAsync(
		ISshKeyExchangeContext context,
		byte number,
		ConcurrentQueue<byte> received,
		CancellationToken cancellationToken)
	{
		SshMessage message = await context.ReceiveAsync(cancellationToken);
		Assert.Equal(number, message.Number);
		received.Enqueue(message.Number);

		return message;
	}

	private byte[] ExchangeHash(ISshKeyExchangeContext context)
	{
		byte[] hash = new byte[Hash.HashLength];
		context.ComputeExchangeHash([], Secret, hash);

		return hash;
	}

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
