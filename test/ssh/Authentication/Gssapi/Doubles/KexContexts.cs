// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Numerics;
using System.Security.Cryptography;
using System.Threading.Channels;

namespace GoldBull.Ssh.Authentication.Gssapi.Doubles;

/// <summary>The message numbers of GSS-API key exchange (RFC 4462 section 2.1, RFC 8732 section 5.1).</summary>
internal static class KexNumbers
{
	public const byte INIT = 30;
	public const byte CONTINUE = 31;
	public const byte COMPLETE = 32;
	public const byte HOSTKEY = 33;
	public const byte ERROR = 34;
}

/// <summary>
/// One side of a key exchange without a transport. Its exchange hash is the digest of the method fields followed by the
/// secret as mpint, so that a test can compute it.
/// </summary>
internal class KexContext(IReadOnlyList<SshMessageDeclaration> declared, bool server) : ISshKeyExchangeContext, ISshRandom
{
	private readonly Channel<SshMessage> _sent = Channel.CreateUnbounded<SshMessage>();
	private readonly Channel<SshMessage> _received = Channel.CreateUnbounded<SshMessage>();

	public string HostKeyAlgorithm { get; init; } = "null";

	public ISshRandom Random => this;

	/// <summary>Gets every message the method sent.</summary>
	public ConcurrentQueue<SshMessage> Sent { get; } = new();

	/// <summary>Gets the method fields and the raw secret of every exchange hash.</summary>
	public ConcurrentQueue<(byte[] Fields, byte[] Secret)> Hashed { get; } = new();

	public static byte[] Hash(ReadOnlySpan<byte> fields, ReadOnlySpan<byte> secret)
	{
		byte[] mpint = new PeerDataWriter().WriteMpint(new BigInteger(secret, isUnsigned: true, isBigEndian: true)).ToArray();

		return SHA256.HashData([.. fields, .. mpint]);
	}

	public void Fill(Span<byte> destination) => RandomNumberGenerator.Fill(destination);

	public void ComputeExchangeHash(ReadOnlySpan<byte> methodFields, ReadOnlySpan<byte> sharedSecret, Span<byte> destination)
	{
		Hashed.Enqueue((methodFields.ToArray(), sharedSecret.ToArray()));
		Hash(methodFields, sharedSecret).CopyTo(destination);
	}

	public async ValueTask SendAsync(SshMessage message, CancellationToken cancellationToken = default)
	{
		Assert.Contains(declared, one => one.Number == message.Number && one.SentByServer == server);
		SshMessage copy = new(message.Number, message.Body.ToArray());
		Sent.Enqueue(copy);
		await _sent.Writer.WriteAsync(copy, cancellationToken);
	}

	public ValueTask<SshMessage> ReceiveAsync(CancellationToken cancellationToken = default) => _received.Reader.ReadAsync(cancellationToken);

	/// <summary>Gives the method a message of the peer.</summary>
	public void Push(byte number, PeerDataWriter body) => Assert.True(_received.Writer.TryWrite(new SshMessage(number, body.ToArray())));

	/// <summary>Waits for the method's next message and fails when the method ends without one.</summary>
	public async Task<SshMessage> NextAsync(Task run, CancellationToken cancellationToken)
	{
		Task<bool> available = _sent.Reader.WaitToReadAsync(cancellationToken).AsTask();

		if (await Task.WhenAny(available, run) == run && !_sent.Reader.TryPeek(out _))
		{
			await run;
			Assert.Fail("The method ended without sending a message.");
		}

		await available;

		return await _sent.Reader.ReadAsync(cancellationToken);
	}

	/// <summary>Passes what each side sends to the other until both runs end.</summary>
	public static async Task LinkAsync(KexContext client, KexContext server, Task clientRun, Task serverRun, CancellationToken cancellationToken)
	{
		using CancellationTokenSource done = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		Task toServer = client.PumpAsync(server, done.Token);
		Task toClient = server.PumpAsync(client, done.Token);

		try
		{
			// A side that fails ends the test at once; the other would wait for a message that never comes.
			await await Task.WhenAny(clientRun, serverRun);
			await Task.WhenAll(clientRun, serverRun);
		}
		finally
		{
			await done.CancelAsync();
			await Task.WhenAll(toServer, toClient).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		}
	}

	private async Task PumpAsync(KexContext peer, CancellationToken cancellationToken)
	{
		await foreach (SshMessage message in _sent.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
		{
			Assert.True(peer._received.Writer.TryWrite(message));
		}
	}
}

internal sealed class ClientKexContext(IReadOnlyList<SshMessageDeclaration> declared) : KexContext(declared, server: false), ISshClientKeyExchangeContext
{
	public string HostName { get; init; } = "server.example.com";
}

internal sealed class ServerKexContext(IReadOnlyList<SshMessageDeclaration> declared) : KexContext(declared, server: true), ISshServerKeyExchangeContext
{
	public ReadOnlyMemory<byte> HostKeyBlob { get; init; }

	public ValueTask<ReadOnlyMemory<byte>> SignExchangeHashAsync(ReadOnlyMemory<byte> exchangeHash, CancellationToken cancellationToken = default) =>
		throw new InvalidOperationException("A GSS method signs nothing with a host key.");
}
