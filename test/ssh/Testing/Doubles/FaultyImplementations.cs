// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Audit.Syslog;

namespace GoldBull.Ssh.Testing.Doubles;

[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "A public test method takes it.")]
public enum CipherFault
{
	/// <summary>Leaves the packet as it is.</summary>
	Nothing,

	/// <summary>Accepts every tag.</summary>
	AcceptsAnything,

	/// <summary>Reads the key of the caller each time instead of a copy.</summary>
	KeepsTheKey,
}

[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "A public test method takes it.")]
public enum KeyExchangeFault
{
	DifferentSecrets,
	SameSecretEveryRun,
	HashLeavesOutTheMessages,
	UndeclaredMessage,
	IgnoresCancellation,
}

[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "A public test method takes it.")]
public enum SinkFault
{
	Loses,
	Repeats,
	SplitsLines,
	ThrowsWhenCancelled,
}

/// <summary>A toy cipher that adds a byte of its key and a counter, with a one-byte-sum tag, and one fault.</summary>
internal sealed class FaultyCipher(CipherFault fault) : ISshCipherAlgorithm
{
	public string Name => "faulty@goldbull.example";

	public int KeyLength => 16;

	public int IvLength => 0;

	public int BlockSize => 8;

	public SshCipherMacMode MacMode => SshCipherMacMode.Integrated;

	public int TagLength => 4;

	public SshPacketLengthEncoding LengthEncoding => SshPacketLengthEncoding.Clear;

	public bool AlignsLengthField => true;

	public bool ExposesNextIv => false;

	public bool RequiresStrictKeyExchange => false;

	public ISshPacketEncryptor CreateEncryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) => new Direction(fault, key.ToArray());

	// The fault of keeping the key is shown by a decryptor that keeps nothing of what it was given.
	public ISshPacketDecryptor CreateDecryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) =>
		new Direction(fault, fault == CipherFault.KeepsTheKey ? new byte[KeyLength] : key.ToArray());

	private sealed class Direction(CipherFault fault, byte[] key) : ISshPacketEncryptor, ISshPacketDecryptor
	{
		public void Encrypt(uint sequenceNumber, Span<byte> packet, Span<byte> tag)
		{
			Apply(sequenceNumber, packet, 1);
			Tag(sequenceNumber, packet, tag);
		}

		public uint ReadPacketLength(uint sequenceNumber, ReadOnlySpan<byte> prefix) => throw new NotSupportedException();

		public bool TryDecrypt(uint sequenceNumber, Span<byte> packet, ReadOnlySpan<byte> tag)
		{
			Span<byte> expected = stackalloc byte[4];
			Tag(sequenceNumber, packet, expected);
			bool right = fault == CipherFault.AcceptsAnything || expected.SequenceEqual(tag);
			Apply(sequenceNumber, packet, -1);

			return right;
		}

		public void Dispose()
		{
		}

		private static void Tag(uint sequenceNumber, ReadOnlySpan<byte> packet, Span<byte> tag)
		{
			Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
			SHA256.HashData(packet, digest);
			digest[0] ^= (byte)sequenceNumber;
			digest[..tag.Length].CopyTo(tag);
		}

		private void Apply(uint sequenceNumber, Span<byte> packet, int direction)
		{
			if (fault == CipherFault.Nothing)
			{
				return;
			}

			for (int i = sizeof(uint); i < packet.Length; i++)
			{
				packet[i] = unchecked((byte)(packet[i] + (direction * (key[i % key.Length] + (int)sequenceNumber + 1))));
			}
		}
	}
}

/// <summary>A MAC that accepts every tag.</summary>
internal sealed class FaultyMac : ISshMacAlgorithm
{
	public string Name => "faulty-mac@goldbull.example";

	public int KeyLength => 32;

	public int TagLength => 32;

	public bool EncryptThenMac => false;

	public ISshMac Create(ReadOnlySpan<byte> key) => new Mac(key.ToArray());

	private sealed class Mac(byte[] key) : ISshMac
	{
		public void Compute(uint sequenceNumber, ReadOnlySpan<byte> packet, Span<byte> tag) => HMACSHA256.HashData(key, packet, tag);

		public bool Verify(uint sequenceNumber, ReadOnlySpan<byte> packet, ReadOnlySpan<byte> tag) => true;

		public void Dispose()
		{
		}
	}
}

/// <summary>
/// A toy method with one fault: each side sends random bytes, and the secret is their hash. It proves nothing about a
/// host key, which the scenarios do not ask of a method that proves the server implicitly.
/// </summary>
internal sealed class FaultyKeyExchange(KeyExchangeFault fault) : ISshKeyExchangeAlgorithm
{
	public string Name => "faulty-kex@goldbull.example";

	public ISshHash Hash { get; } = new Sha256();

	public SshSharedSecretEncoding SharedSecretEncoding => default;

	public SshServerProof ServerProof => SshServerProof.Implicit;

	public SshHostKeyCapabilities RequiredHostKeyCapabilities => default;

	public int SecurityStrength => 128;

	public IReadOnlyList<SshMessageDeclaration> Messages { get; } = [new(30, SentByServer: false, 1), new(31, SentByServer: true, 1)];

	public async ValueTask<SshKeyExchangeResult> RunClientAsync(ISshClientKeyExchangeContext context, CancellationToken cancellationToken = default)
	{
		byte[] mine = Nonce(context);
		await context.SendAsync(new SshMessage(fault == KeyExchangeFault.UndeclaredMessage ? (byte)32 : (byte)30, mine), cancellationToken);
		SshMessage reply = await context.ReceiveAsync(fault == KeyExchangeFault.IgnoresCancellation ? CancellationToken.None : cancellationToken);

		if (fault == KeyExchangeFault.IgnoresCancellation)
		{
			await Task.Delay(TimeSpan.FromSeconds(60), CancellationToken.None);
		}

		return Result(context, mine, reply.Body.ToArray(), side: 0);
	}

	public async ValueTask<SshKeyExchangeResult> RunServerAsync(ISshServerKeyExchangeContext context, CancellationToken cancellationToken = default)
	{
		SshMessage request = await context.ReceiveAsync(cancellationToken);
		byte[] mine = Nonce(context);
		await context.SendAsync(new SshMessage(31, mine), cancellationToken);

		return Result(context, request.Body.ToArray(), mine, side: 1);
	}

	private byte[] Nonce(ISshKeyExchangeContext context)
	{
		byte[] nonce = new byte[32];

		if (fault != KeyExchangeFault.SameSecretEveryRun)
		{
			context.Random.Fill(nonce);
		}

		return nonce;
	}

	private SshKeyExchangeResult Result(ISshKeyExchangeContext context, byte[] client, byte[] server, byte side)
	{
		byte[] both = [.. client, .. server];
		byte[] secret = SHA256.HashData(both);

		if (fault == KeyExchangeFault.DifferentSecrets)
		{
			secret[0] ^= side;
		}

		byte[] hash = new byte[Hash.HashLength];
		bool blind = fault == KeyExchangeFault.HashLeavesOutTheMessages;
		context.ComputeExchangeHash(blind ? [] : both, blind ? [] : secret, hash);

		return new SshKeyExchangeResult { SharedSecret = secret, ExchangeHash = hash };
	}

	private sealed class Sha256 : ISshHash
	{
		public int HashLength => SHA256.HashSizeInBytes;

		public void ComputeHash(ReadOnlySpan<byte> data, Span<byte> destination) => SHA256.HashData(data, destination);

		public ISshIncrementalHash CreateIncremental() => throw new NotSupportedException();
	}
}

/// <summary>A sink that keeps its records in memory, with one fault.</summary>
internal sealed class FaultySink(SinkFault fault) : ISshAuditSinkContractHarness, ISshAuditSink
{
	private readonly ConcurrentQueue<string> _records = new();

	public ISshAuditSink Sink => this;

	public ValueTask WriteAsync(SshAuditEvent auditEvent, SshAuditChainLink? chain = null, CancellationToken cancellationToken = default)
	{
		if (fault == SinkFault.ThrowsWhenCancelled && cancellationToken.IsCancellationRequested)
		{
			throw new InvalidOperationException("Cancelled, said the wrong way.");
		}

		string record = $"{auditEvent.UserName} {auditEvent.Target}";

		if (fault == SinkFault.Loses && auditEvent.Sequence == 2)
		{
			return ValueTask.CompletedTask;
		}

		foreach (string line in fault == SinkFault.SplitsLines ? record.Split('\n') : [record])
		{
			_records.Enqueue(line);
		}

		if (fault == SinkFault.Repeats && auditEvent.Sequence == 2)
		{
			_records.Enqueue(record);
		}

		return ValueTask.CompletedTask;
	}

	public ValueTask<IReadOnlyList<string>> ReadStoredAsync(CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<IReadOnlyList<string>>([.. _records]);

	public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

/// <summary>The syslog exporter of the libraries, over a transport that keeps the messages.</summary>
internal sealed class SyslogHarness : ISshAuditSinkContractHarness, ISshSyslogTransport
{
	private readonly ConcurrentQueue<string> _messages = new();
	private readonly SshSyslogExporter _exporter;

	public SyslogHarness() => _exporter = new SshSyslogExporter(new SshSyslogOptions { Host = "collector.example", EnterpriseNumber = 32473 }, this);

	public ISshAuditSink Sink => _exporter;

	public ValueTask SendAsync(ReadOnlyMemory<byte> message, CancellationToken cancellationToken = default)
	{
		_messages.Enqueue(System.Text.Encoding.UTF8.GetString(message.Span));

		return ValueTask.CompletedTask;
	}

	// Disposing the exporter sends what still waits.
	public async ValueTask<IReadOnlyList<string>> ReadStoredAsync(CancellationToken cancellationToken = default)
	{
		await _exporter.DisposeAsync();

		return [.. _messages];
	}

	async ValueTask IAsyncDisposable.DisposeAsync() => await _exporter.DisposeAsync();
}
