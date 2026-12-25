// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Binary;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Broker;

/// <summary>Writes the fields of one message.</summary>
internal delegate void SshBrokerFields(ref SshDataWriter writer);

/// <summary>One message as it arrived, without its length and version.</summary>
internal readonly record struct SshBrokerMessage(byte Type, ReadOnlyMemory<byte> Fields);

/// <summary>
/// The numbers of the protocol between the broker and its clients, and its limits. The fields are encoded as SSH encodes
/// its own.
/// </summary>
/// <remarks>Specification: none (GoldBull design); <c>docs/dev/ssh/broker.md</c>.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Constants of this repository are upper case.")]
internal static class SshBrokerProtocol
{
	public const byte VERSION = 1;

	public const byte CONNECT = 1;
	public const byte CONNECTED = 2;
	public const byte FAILED = 3;
	public const byte OPEN = 4;
	public const byte OPENED = 5;
	public const byte DATA = 6;
	public const byte WINDOW = 7;
	public const byte REQUEST = 8;
	public const byte REPLY = 9;
	public const byte EOF = 10;
	public const byte CLOSE = 11;
	public const byte DISCONNECTED = 12;

	// The codes of FAILED for CONNECT.
	public const uint TARGET_REFUSED = 1;
	public const uint NOT_REACHED = 2;
	public const uint HOST_KEY_REFUSED = 3;
	public const uint AUTHENTICATION_FAILED = 4;
	public const uint OTHER_FAILURE = 5;
	public const uint TOO_MANY_CONNECTIONS = 6;
	public const uint OUT_OF_RANGE = 7;

	public const int MAXIMUM_LENGTH = 262144;
	public const int MAXIMUM_DATA = 32 * 1024;
	public const int MAXIMUM_SSH_PAYLOAD = 32768;
	public const int MAXIMUM_HOST = 255;
	public const int MAXIMUM_USER = 255;
	public const int MAXIMUM_NAME = 256;
	public const int MAXIMUM_CLIENTS = 64;
	public const int MAXIMUM_UNANSWERED = 64;
	public const int MAXIMUM_CONNECTIONS = 32;
	public const int MAXIMUM_CLIENT_CHANNELS = 32;
	public const int MAXIMUM_CONNECTION_CHANNELS = 64;
	public const int MAXIMUM_QUEUED = 2 * 1024 * 1024;
	public const int MAXIMUM_QUEUED_DATA = 1024 * 1024;
	public const int CLIENT_WINDOW = 64 * 1024;
	public const int MINIMUM_BUFFERED = 2 * 1024 * 1024;

	public const string SESSION = "session";
	public const string DIRECT_TCPIP = "direct-tcpip";
	public const string XON_XOFF = "xon-xoff";

	public static readonly TimeSpan FirstMessageTime = TimeSpan.FromSeconds(10);
	public static readonly TimeSpan MessageTime = TimeSpan.FromSeconds(30);
	public static readonly TimeSpan WriteTime = TimeSpan.FromSeconds(30);
	public static readonly TimeSpan ConnectTime = TimeSpan.FromSeconds(10);

	/// <summary>How long the lookup of a host key may take before a shared connection is used again.</summary>
	public static readonly TimeSpan LookupTime = TimeSpan.FromSeconds(30);

	/// <summary>The whole of one message: its length, the version, the type and the fields.</summary>
	public static byte[] Frame(byte type, SshBrokerFields fields)
	{
		ArrayBufferWriter<byte> buffer = new(64);
		SshDataWriter writer = new(buffer);
		writer.WriteUInt32(0);
		writer.WriteByte(VERSION);
		writer.WriteByte(type);
		fields(ref writer);

		byte[] frame = buffer.WrittenSpan.ToArray();
		BinaryPrimitives.WriteUInt32BigEndian(frame, (uint)(frame.Length - sizeof(uint)));

		return frame;
	}

	/// <summary>A message whose only field is a number, such as EOF and CLOSE.</summary>
	public static byte[] Frame(byte type, uint number) => Frame(type, (ref SshDataWriter writer) => writer.WriteUInt32(number));

	public static byte[] Window(uint channel, uint bytes) => Frame(WINDOW, (ref SshDataWriter writer) =>
	{
		writer.WriteUInt32(channel);
		writer.WriteUInt32(bytes);
	});

	public static byte[] Data(uint channel, uint dataType, ReadOnlyMemory<byte> data) => Frame(DATA, (ref SshDataWriter writer) =>
	{
		writer.WriteUInt32(channel);
		writer.WriteUInt32(dataType);
		writer.WriteString(data.Span);
	});

	public static byte[] Request(uint channel, string name, bool wantReply, ReadOnlyMemory<byte> data) => Frame(REQUEST, (ref SshDataWriter writer) =>
	{
		writer.WriteUInt32(channel);
		writer.WriteString(name);
		writer.WriteBoolean(wantReply);
		writer.WriteString(data.Span);
	});

	/// <summary>Refuses fields that have bytes left over.</summary>
	public static void End(scoped ref SshDataReader reader)
	{
		if (reader.Remaining != 0)
		{
			throw new InvalidDataException("A message of the broker protocol has bytes left over.");
		}
	}
}

/// <summary>Reads the messages of one connection, each within its time.</summary>
/// <param name="stream">The connection.</param>
/// <param name="clock">The clock of the time a message has to arrive.</param>
/// <param name="read">The bytes that were already read from the connection.</param>
internal sealed class SshBrokerReader(Stream stream, TimeProvider clock, ReadOnlyMemory<byte> read)
{
	private ReadOnlyMemory<byte> _early = read;

	/// <summary>Reads one message.</summary>
	/// <returns>The message, or <see langword="null"/> when the connection ended between messages.</returns>
	/// <exception cref="InvalidDataException">Thrown for another version, a wrong length or a message cut short.</exception>
	public async ValueTask<SshBrokerMessage?> ReadAsync(CancellationToken cancellationToken)
	{
		byte[] length = new byte[sizeof(uint)];
		int count = await ReadSomeAsync(length, cancellationToken).ConfigureAwait(false);

		if (count == 0)
		{
			return null;
		}

		using CancellationTokenSource limit = new(SshBrokerProtocol.MessageTime, clock);
		using CancellationTokenSource both = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
		await FillAsync(length.AsMemory(count), both.Token).ConfigureAwait(false);
		uint size = BinaryPrimitives.ReadUInt32BigEndian(length);

		if (size is < 2 or > SshBrokerProtocol.MAXIMUM_LENGTH)
		{
			throw new InvalidDataException("A message of the broker protocol has a wrong length.");
		}

		byte[] body = new byte[size];
		await FillAsync(body, both.Token).ConfigureAwait(false);

		return body[0] == SshBrokerProtocol.VERSION
			? new SshBrokerMessage(body[1], body.AsMemory(2))
			: throw new InvalidDataException("A message of the broker protocol is of another version.");
	}

	private async ValueTask FillAsync(Memory<byte> buffer, CancellationToken cancellationToken)
	{
		while (!buffer.IsEmpty)
		{
			int count = await ReadSomeAsync(buffer, cancellationToken).ConfigureAwait(false);

			if (count == 0)
			{
				throw new InvalidDataException("A message of the broker protocol was cut short.");
			}

			buffer = buffer[count..];
		}
	}

	private ValueTask<int> ReadSomeAsync(Memory<byte> buffer, CancellationToken cancellationToken)
	{
		if (_early.IsEmpty)
		{
			return stream.ReadAsync(buffer, cancellationToken);
		}

		int count = Math.Min(buffer.Length, _early.Length);
		_early[..count].CopyTo(buffer);
		_early = _early[count..];

		return ValueTask.FromResult(count);
	}
}

/// <summary>Wakes whoever waits for a state to change.</summary>
internal sealed class SshBrokerSignal
{
	private TaskCompletionSource _next = new(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <summary>Gets a task that completes at the next change. Taken under the lock of the state it waits for.</summary>
	public Task Next => Volatile.Read(ref _next).Task;

	public void Set() => Interlocked.Exchange(ref _next, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).TrySetResult();
}
