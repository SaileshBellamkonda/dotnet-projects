// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Threading.Channels;

namespace GoldBull.Ssh.Testing.Contracts;

/// <summary>Both sides of one key exchange, joined in memory, with one message of them changed on request.</summary>
/// <remarks>
/// <para>
/// Specification: RFC 4253 sections 7 and 8.
/// </para>
/// </remarks>
internal sealed class SshKeyExchangeContractRun
{
	private static readonly TimeSpan _limit = TimeSpan.FromSeconds(30);

	private readonly Channel<SshMessage> _toServer = Channel.CreateUnbounded<SshMessage>();
	private readonly Channel<SshMessage> _toClient = Channel.CreateUnbounded<SshMessage>();
	private readonly Func<int, ReadOnlyMemory<byte>, byte[]>? _change;
	private int _sent;

	private SshKeyExchangeContractRun(ISshKeyExchangeAlgorithm algorithm, Func<int, ReadOnlyMemory<byte>, byte[]>? change)
	{
		Algorithm = algorithm;
		_change = change;
	}

	public ISshKeyExchangeAlgorithm Algorithm { get; }

	/// <summary>Gets what the method did that its declaration does not cover.</summary>
	public List<string> Violations { get; } = [];

	/// <summary>Gets how many messages both sides sent.</summary>
	public int Messages => _sent;

	public byte[] HostKey { get; } = RandomNumberGenerator.GetBytes(64);

	/// <summary>Gets what the server had signed, and the signature it got.</summary>
	public byte[]? SignedHash { get; private set; }

	public byte[]? Signature { get; private set; }

	/// <summary>Gets the result of each side, or why it has none.</summary>
	public (SshKeyExchangeResult? Result, Exception? Failure) Client { get; private set; }

	public (SshKeyExchangeResult? Result, Exception? Failure) Server { get; private set; }

	/// <summary>Runs both sides to their end.</summary>
	/// <param name="algorithm">The method.</param>
	/// <param name="change">Gives the body to deliver for the message of an index; <see langword="null"/> to change none.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	public static async Task<SshKeyExchangeContractRun> StartAsync(
		ISshKeyExchangeAlgorithm algorithm,
		Func<int, ReadOnlyMemory<byte>, byte[]>? change,
		CancellationToken cancellationToken)
	{
		SshKeyExchangeContractRun run = new(algorithm, change);
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		limit.CancelAfter(_limit);
		Task<(SshKeyExchangeResult?, Exception?)> client = run.RunSideAsync(server: false, limit.Token);
		Task<(SshKeyExchangeResult?, Exception?)> server = run.RunSideAsync(server: true, limit.Token);
		run.Client = await client.ConfigureAwait(false);
		run.Server = await server.ConfigureAwait(false);
		cancellationToken.ThrowIfCancellationRequested();

		return run;
	}

	/// <summary>Runs one side with a peer that never says anything.</summary>
	/// <param name="algorithm">The method.</param>
	/// <param name="server">Which side.</param>
	/// <param name="cancellationToken">The token the method gets.</param>
	public static async Task RunAloneAsync(ISshKeyExchangeAlgorithm algorithm, bool server, CancellationToken cancellationToken)
	{
		await Task.Yield();
		_ = await new SshKeyExchangeContractRun(algorithm, change: null).RunMethodAsync(server, cancellationToken).ConfigureAwait(false);
	}

	private Task<SshKeyExchangeResult> RunMethodAsync(bool server, CancellationToken cancellationToken)
	{
		Side side = new(this, server);

		return server
			? Algorithm.RunServerAsync(side, cancellationToken).AsTask()
			: Algorithm.RunClientAsync(side, cancellationToken).AsTask();
	}

	private async Task<(SshKeyExchangeResult?, Exception?)> RunSideAsync(bool server, CancellationToken cancellationToken)
	{
		// The method starts on another thread, so that one that never yields does not hold up its peer.
		await Task.Yield();

		try
		{
			// Bounded, so that a method which ignores the token fails the scenario instead of hanging it.
			SshKeyExchangeResult result = await RunMethodAsync(server, cancellationToken).WaitAsync(cancellationToken).ConfigureAwait(false);

			return (result, null);
		}
#pragma warning disable CA1031 // Any failure of the method under test ends the exchange and is what is looked at.
		catch (Exception exception)
#pragma warning restore CA1031
		{
			return (null, exception);
		}
		finally
		{
			// The peer gets no further message, as when a connection ends.
			_ = (server ? _toClient : _toServer).Writer.TryComplete();
		}
	}

	private sealed class Side(SshKeyExchangeContractRun run, bool server) : ISshClientKeyExchangeContext, ISshServerKeyExchangeContext, ISshRandom
	{
		private readonly Dictionary<byte, int> _sent = [];
		private readonly Dictionary<byte, int> _received = [];

		public string HostKeyAlgorithm => "ecdsa-sha2-nistp256";

		public ISshRandom Random => this;

		public string HostName => "contract.example";

		public ReadOnlyMemory<byte> HostKeyBlob => run.HostKey;

		public void Fill(Span<byte> destination) => RandomNumberGenerator.Fill(destination);

		public ValueTask SendAsync(SshMessage message, CancellationToken cancellationToken = default)
		{
			cancellationToken.ThrowIfCancellationRequested();

			if (!Declared(message.Number, server, _sent))
			{
				run.Violate($"The {Name} sends message {message.Number}, which is not declared for it or is sent too often.");

				throw new ArgumentException("The message is not declared.", nameof(message));
			}

			int index = Interlocked.Increment(ref run._sent) - 1;
			byte[] body = run._change?.Invoke(index, message.Body) ?? message.Body.ToArray();
			_ = (server ? run._toClient : run._toServer).Writer.TryWrite(message with { Body = body });

			return ValueTask.CompletedTask;
		}

		public async ValueTask<SshMessage> ReceiveAsync(CancellationToken cancellationToken = default)
		{
			SshMessage message;

			try
			{
				message = await (server ? run._toServer : run._toClient).Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
			}
			catch (ChannelClosedException exception)
			{
				throw new SshDisconnectedException("The other side ended.", exception) { DisconnectReason = SshDisconnectReason.ConnectionLost };
			}

			if (!Declared(message.Number, !server, _received))
			{
				run.Violate($"Message {message.Number} arrives at the {Name}, which does not expect it or not so often.");

				throw new SshDisconnectedException("The message is not declared.") { DisconnectReason = SshDisconnectReason.ProtocolError };
			}

			return message;
		}

		public void ComputeExchangeHash(ReadOnlySpan<byte> methodFields, ReadOnlySpan<byte> sharedSecret, Span<byte> destination)
		{
			byte[] input = new byte[sizeof(int) + methodFields.Length + sharedSecret.Length];
			BinaryPrimitives.WriteInt32BigEndian(input, methodFields.Length);
			methodFields.CopyTo(input.AsSpan(sizeof(int)));
			sharedSecret.CopyTo(input.AsSpan(sizeof(int) + methodFields.Length));
			run.Algorithm.Hash.ComputeHash(input, destination);
			CryptographicOperations.ZeroMemory(input);
		}

		public ValueTask<ReadOnlyMemory<byte>> SignExchangeHashAsync(ReadOnlyMemory<byte> exchangeHash, CancellationToken cancellationToken = default)
		{
			run.SignedHash = exchangeHash.ToArray();
			run.Signature = RandomNumberGenerator.GetBytes(64);

			return ValueTask.FromResult<ReadOnlyMemory<byte>>(run.Signature.ToArray());
		}

		private string Name => server ? "server" : "client";

		private bool Declared(byte number, bool sentByServer, Dictionary<byte, int> counts)
		{
			counts[number] = counts.GetValueOrDefault(number) + 1;

			return run.Algorithm.Messages.Any(declared => declared.Number == number
				&& declared.SentByServer == sentByServer
				&& counts[number] <= declared.MaximumCount);
		}
	}

	private void Violate(string violation)
	{
		lock (Violations)
		{
			Violations.Add(violation);
		}
	}
}
