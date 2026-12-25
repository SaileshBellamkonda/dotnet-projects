// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.IO.Pipes;
using System.Net.Sockets;

namespace GoldBull.Ssh.Broker.Doubles;

/// <summary>One message as the broker design page defines it.</summary>
internal sealed record BrokerMessage(byte Type, byte[] Fields)
{
	public PeerDataReader Reader => new(Fields);
}

/// <summary>A client that writes the broker protocol by hand, from its design page.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
internal sealed class RawBrokerClient : IAsyncDisposable
{
	public const byte VERSION = 1;
	public const int MAXIMUM_LENGTH = 262144;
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
	public const uint WINDOW_GRANT = 1024 * 1024;

	private readonly Stream _stream;
	private readonly CancellationToken _token;

	private RawBrokerClient(Stream stream, CancellationToken token)
	{
		_stream = stream;
		_token = token;
	}

	/// <summary>Gets every byte the broker sent.</summary>
	public List<byte> Received { get; } = [];

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client owns the stream it is given.")]
	public static async Task<RawBrokerClient> OpenAsync(string endpoint, CancellationToken cancellationToken)
	{
		if (OperatingSystem.IsWindows())
		{
			NamedPipeClientStream pipe = new(".", endpoint, PipeDirection.InOut, PipeOptions.Asynchronous);
			await pipe.ConnectAsync(cancellationToken);

			return new RawBrokerClient(pipe, cancellationToken);
		}

		Socket socket = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
		await socket.ConnectAsync(new UnixDomainSocketEndPoint(endpoint), cancellationToken);

		return new RawBrokerClient(new NetworkStream(socket, ownsSocket: true), cancellationToken);
	}

	public static byte[] Frame(byte type, byte[] fields, byte version = VERSION, int? length = null)
	{
		byte[] frame = new byte[6 + fields.Length];
		BinaryPrimitives.WriteInt32BigEndian(frame, length ?? (2 + fields.Length));
		frame[4] = version;
		frame[5] = type;
		fields.CopyTo(frame, 6);

		return frame;
	}

	public Task SendAsync(byte type, PeerDataWriter fields) => SendRawAsync(Frame(type, fields.ToArray()));

	public async Task SendRawAsync(byte[] bytes)
	{
		await _stream.WriteAsync(bytes, _token);
		await _stream.FlushAsync(_token);
	}

	public async Task<BrokerMessage> ReceiveAsync()
	{
		byte[] header = await ReadAsync(4);
		byte[] body = await ReadAsync(BinaryPrimitives.ReadInt32BigEndian(header));
		Assert.Equal(VERSION, body[0]);

		return new BrokerMessage(body[1], body[2..]);
	}

	/// <summary>Reads until a message of <paramref name="type"/> arrives, past data, window and request messages.</summary>
	public async Task<BrokerMessage> ReceiveAsync(byte type)
	{
		BrokerMessage message = await ReceiveAsync();

		while (message.Type != type)
		{
			Assert.Contains(message.Type, new[] { DATA, WINDOW, REQUEST, EOF, CLOSE });
			message = await ReceiveAsync();
		}

		return message;
	}

	/// <summary>The fields of a CONNECT with the given request number.</summary>
	public static PeerDataWriter Target(uint request = 1, string host = "server.example", uint port = 22, string user = "alice", string profile = "") =>
		new PeerDataWriter().WriteUInt32(request).WriteString(host).WriteUInt32(port).WriteString(user).WriteString(profile).WriteString(string.Empty);

	/// <summary>Connects to the server's default target and gives the broker's number of the connection.</summary>
	public async Task<uint> ConnectTargetAsync(string host = "server.example")
	{
		await SendAsync(CONNECT, Target(host: host));
		PeerDataReader reply = (await ReceiveAsync(CONNECTED)).Reader;
		Assert.Equal(1u, reply.ReadUInt32());

		return reply.ReadUInt32();
	}

	/// <summary>Sends an OPEN for a session and gives the message that answers it.</summary>
	public async Task<BrokerMessage> OpenSessionAsync(uint connection, uint request = 2)
	{
		await SendAsync(OPEN, new PeerDataWriter().WriteUInt32(request).WriteUInt32(connection).WriteString("session").WriteString(string.Empty));
		BrokerMessage answer = await ReceiveAsync();

		while (answer.Type is not (OPENED or FAILED))
		{
			answer = await ReceiveAsync();
		}

		return answer;
	}

	/// <summary>Opens a session channel, runs <paramref name="command"/> and gives the channel's number.</summary>
	public async Task<uint> ExecAsync(uint connection, string command, uint window = WINDOW_GRANT)
	{
		BrokerMessage answer = await OpenSessionAsync(connection);
		Assert.Equal(OPENED, answer.Type);
		PeerDataReader opened = answer.Reader;
		Assert.Equal(2u, opened.ReadUInt32());
		uint channel = opened.ReadUInt32();
		await SendAsync(WINDOW, new PeerDataWriter().WriteUInt32(channel).WriteUInt32(window));
		await SendAsync(REQUEST, new PeerDataWriter().WriteUInt32(channel).WriteString("exec").WriteBoolean(true).WriteString(new PeerDataWriter().WriteString(command).ToArray()));
		PeerDataReader reply = (await ReceiveAsync(REPLY)).Reader;
		Assert.Equal(channel, reply.ReadUInt32());
		Assert.True(reply.ReadBoolean());

		return channel;
	}

	/// <summary>Reads whatever is left until the broker closes, or fails the test with the token.</summary>
	public async Task UntilClosedAsync()
	{
		byte[] buffer = new byte[4096];

		try
		{
			int read = await _stream.ReadAsync(buffer, _token);

			while (read > 0)
			{
				Received.AddRange(buffer.AsSpan(0, read));
				read = await _stream.ReadAsync(buffer, _token);
			}
		}
		catch (Exception failure) when (failure is IOException or ObjectDisposedException)
		{
			// A reset is a close too, and a pipe cannot be read after its writes were ended.
		}
	}

	/// <summary>Says that nothing more follows, as a client that stops in the middle of a message does.</summary>
	public void ShutdownWrites()
	{
		if (_stream is NetworkStream network)
		{
			network.Socket.Shutdown(SocketShutdown.Send);
		}
		else
		{
			_stream.Dispose();
		}
	}

	public ValueTask DisposeAsync() => _stream.DisposeAsync();

	private async Task<byte[]> ReadAsync(int count)
	{
		byte[] bytes = new byte[count];
		await _stream.ReadExactlyAsync(bytes, _token);
		Received.AddRange(bytes);

		return bytes;
	}
}
