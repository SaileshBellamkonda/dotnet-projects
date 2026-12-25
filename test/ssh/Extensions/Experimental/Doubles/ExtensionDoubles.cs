// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;

using GoldBull.Ssh.Protocol.Keys;
using GoldBull.Ssh.TestKit.InMemory;
using GoldBull.Ssh.TestKit.Peers;

namespace GoldBull.Ssh.Extensions.Experimental.Doubles;

/// <summary>Keys made for one test.</summary>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The key of the library owns what it is given.")]
internal static class TestKeys
{
	public static SshEcdsaPrivateKey Ecdsa() => new(ECDsa.Create(ECCurve.NamedCurves.nistP256));

	public static SshRsaPrivateKey Rsa() => new(RSA.Create(2048));

	/// <summary>Makes a key of the library that signs as a key the test also holds.</summary>
	public static SshEcdsaPrivateKey CopyOf(ECDsa key) => new(ECDsa.Create(key.ExportParameters(includePrivateParameters: true)));
}

/// <summary>Pre-authentication as the test computes it (preauth section 3).</summary>
internal static class PreAuth
{
	public static string Response(string challenge, ReadOnlySpan<byte> secret)
	{
		byte[] input = new PeerDataWriter().WriteString(challenge).WriteString(secret.ToArray()).ToArray();
		byte[] proof = HMACSHA256.HashData(SHA256.HashData(input), Encoding.ASCII.GetBytes(challenge));

		return Convert.ToBase64String(proof, 0, 8).TrimEnd('=');
	}

	/// <summary>Reads the challenge out of a server identification line.</summary>
	public static string Challenge(string line)
	{
		int comment = line.IndexOf(' ', StringComparison.Ordinal);
		Assert.True(comment > 0, $"The line '{line}' has no comment.");
		string first = line[(comment + 1)..].Split(',')[0];
		Assert.StartsWith("C=", first, StringComparison.Ordinal);

		return first[2..];
	}
}

/// <summary>Trusts every host key.</summary>
internal sealed class TrustingVerifier : ISshHostKeyVerifier
{
	public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted });
}

/// <summary>A known-hosts store that trusts one key for the test host.</summary>
internal sealed class OneHost(SshPublicKey key) : ISshKnownHostStore
{
	public ValueTask<IReadOnlyList<SshKnownHost>> FindAsync(string hostName, int port, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<IReadOnlyList<SshKnownHost>>(
			[new SshKnownHost { HostName = hostName, Port = port, Key = key, Kind = SshKnownHostKind.Trusted }]);

	public ValueTask AddAsync(SshKnownHost entry, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

	public ValueTask<bool> RemoveAsync(SshKnownHost entry, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

	public ValueTask<bool> ReplaceAsync(SshKnownHost current, SshKnownHost replacement, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);
}

/// <summary>A listener of the server library whose connections come from the address the test names.</summary>
internal sealed class QueueListener : ISshServerListenerFactory, ISshServerListener
{
	private readonly Channel<InMemoryCarrier> _queue = Channel.CreateUnbounded<InMemoryCarrier>();

	public EndPoint? LocalEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 22);

	/// <summary>Gets or sets what wraps the server's end, so that a test can watch what arrives.</summary>
	public Func<ISshCarrier, ISshCarrier> Wrap { get; set; } = carrier => carrier;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server owns its end and the caller the other.")]
	public InMemoryCarrier Connect(IPAddress? from = null)
	{
		(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair(
			clientEndPoint: new IPEndPoint(from ?? IPAddress.Parse("192.0.2.1"), 50000),
			serverEndPoint: LocalEndPoint);
		_queue.Writer.TryWrite(server);

		return client;
	}

	public ValueTask<ISshServerListener> ListenAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult<ISshServerListener>(this);

	public async ValueTask<ISshCarrier> AcceptAsync(CancellationToken cancellationToken = default) =>
		Wrap(await _queue.Reader.ReadAsync(cancellationToken).ConfigureAwait(false));

	public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

/// <summary>A connector of the client library to a <see cref="QueueListener"/>.</summary>
internal sealed class QueueConnector(QueueListener listener) : ISshCarrierConnector
{
	/// <summary>Gets or sets what wraps the client's end, so that a test can watch what arrives.</summary>
	public Func<ISshCarrier, ISshCarrier> Wrap { get; set; } = carrier => carrier;

	public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(Wrap(listener.Connect()));
}

/// <summary>The identification line and the first KEXINIT in what one end read.</summary>
internal static class Seen
{
	public static (string Line, SshKeyExchangeInit Offer) Parse(byte[] bytes)
	{
		int end = Array.IndexOf(bytes, (byte)'\n');
		string line = Encoding.UTF8.GetString(bytes, 0, end).TrimEnd('\r');
		int length = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(end + 1));
		int padding = bytes[end + 5];
		byte[] payload = bytes[(end + 6)..(end + 5 + length - padding)];

		return (line, SshKeyExchangeInit.Parse(payload));
	}
}

/// <summary>A consumer's compression that records that it was chosen.</summary>
internal sealed class NamedCompression(string name, ConcurrentQueue<string> created) : ISshCompressionAlgorithm
{
	public string Name => name;

	public bool StartsAfterAuthentication => false;

	public ISshCompressor CreateCompressor()
	{
		created.Enqueue(name);

		return new Copier();
	}

	public ISshDecompressor CreateDecompressor() => new Copier();

	private sealed class Copier : ISshCompressor, ISshDecompressor
	{
		public void Compress(ReadOnlySpan<byte> payload, IBufferWriter<byte> output) => output.Write(payload);

		public void Decompress(ReadOnlySpan<byte> data, IBufferWriter<byte> output, int maximumLength) => output.Write(data);

		public void Dispose()
		{
		}
	}
}

/// <summary>
/// A consumer's cipher with two keys in one: 32 bytes for the packet and 32 for its length, a tag of its own and no MAC.
/// It is no real cipher; it only shows what the library gives a plugged-in one.
/// </summary>
internal sealed class TwoKeyCipher : ISshCipherAlgorithm
{
	public const string NAME = "two-key@example.com";

	public ConcurrentQueue<byte[]> Keys { get; } = new();

	public string Name => NAME;

	public int KeyLength => 64;

	public int IvLength => 0;

	public int BlockSize => 8;

	public SshCipherMacMode MacMode => SshCipherMacMode.Integrated;

	public int TagLength => 16;

	public SshPacketLengthEncoding LengthEncoding => SshPacketLengthEncoding.EncryptedSeparately;

	public bool AlignsLengthField => false;

	public bool ExposesNextIv => false;

	public bool RequiresStrictKeyExchange => false;

	public ISshPacketEncryptor CreateEncryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) => Keep(key);

	public ISshPacketDecryptor CreateDecryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) => Keep(key);

	private Direction Keep(ReadOnlySpan<byte> key)
	{
		Keys.Enqueue(key.ToArray());

		return new Direction(key.ToArray());
	}

	private sealed class Direction(byte[] key) : ISshPacketEncryptor, ISshPacketDecryptor
	{
		public void Encrypt(uint sequenceNumber, Span<byte> packet, Span<byte> tag)
		{
			Tag(sequenceNumber, packet, tag);
			Xor(key.AsSpan(32), sequenceNumber, packet[..4]);
			Xor(key.AsSpan(0, 32), sequenceNumber, packet[4..]);
		}

		public uint ReadPacketLength(uint sequenceNumber, ReadOnlySpan<byte> prefix)
		{
			Span<byte> length = stackalloc byte[4];
			prefix[..4].CopyTo(length);
			Xor(key.AsSpan(32), sequenceNumber, length);

			return BinaryPrimitives.ReadUInt32BigEndian(length);
		}

		public bool TryDecrypt(uint sequenceNumber, Span<byte> packet, ReadOnlySpan<byte> tag)
		{
			Xor(key.AsSpan(32), sequenceNumber, packet[..4]);
			Xor(key.AsSpan(0, 32), sequenceNumber, packet[4..]);
			Span<byte> expected = stackalloc byte[16];
			Tag(sequenceNumber, packet, expected);

			return CryptographicOperations.FixedTimeEquals(expected, tag);
		}

		public void Dispose()
		{
		}

		private static void Xor(ReadOnlySpan<byte> key, uint sequenceNumber, Span<byte> data)
		{
			Span<byte> input = stackalloc byte[8];
			BinaryPrimitives.WriteUInt32BigEndian(input, sequenceNumber);

			for (int offset = 0; offset < data.Length; offset += 32)
			{
				BinaryPrimitives.WriteInt32BigEndian(input[4..], offset);
				byte[] block = HMACSHA256.HashData(key, input);

				for (int i = 0; i < block.Length && offset + i < data.Length; i++)
				{
					data[offset + i] ^= block[i];
				}
			}
		}

		private void Tag(uint sequenceNumber, ReadOnlySpan<byte> packet, Span<byte> tag)
		{
			byte[] input = new PeerDataWriter().WriteUInt32(sequenceNumber).WriteString(packet.ToArray()).ToArray();
			HMACSHA256.HashData(key.AsSpan(0, 32), input).AsSpan(0, tag.Length).CopyTo(tag);
		}
	}
}
