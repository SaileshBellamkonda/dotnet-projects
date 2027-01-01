// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;

using GoldBull.Ssh.Channels;

using ILibraryChannel = GoldBull.Ssh.Channels.ISshChannel;
using LibraryChannelOptions = GoldBull.Ssh.Channels.SshChannelOptions;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Opens a <c>direct-tcpip</c> channel, which asks the server of a connection to open a TCP connection to a host and port on its side of the network (RFC 4254 section 7.2).
/// </summary>
internal static class SshTcpChannel
{
	private const string CHANNEL_TYPE = "direct-tcpip";

	// Nothing listens on this side for the channel, so it says that it comes from the loopback address and no port.
	private const string ORIGINATOR = "127.0.0.1";

	/// <summary>Opens a channel to a target.</summary>
	/// <param name="connection">The connection whose server makes the TCP connection.</param>
	/// <param name="host">The target host, as the server resolves it.</param>
	/// <param name="port">The target port.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the channel to open.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the open channel, which the caller disposes.</returns>
	/// <exception cref="SshChannelOpenException">The server refused the channel.</exception>
	internal static ValueTask<ILibraryChannel> OpenAsync(ISshConnection connection, string host, int port, CancellationToken cancellationToken) =>
		connection.OpenChannelAsync(CHANNEL_TYPE, new LibraryChannelOptions { Data = Encode(host, port) }, cancellationToken);

	// string host, uint32 port, string originator address, uint32 originator port.
	private static byte[] Encode(string host, int port)
	{
		byte[] name = Encoding.UTF8.GetBytes(host);
		byte[] originator = Encoding.ASCII.GetBytes(ORIGINATOR);
		byte[] data = new byte[sizeof(int) + name.Length + sizeof(int) + sizeof(int) + originator.Length + sizeof(int)];
		Span<byte> rest = data;
		rest = WriteString(rest, name);
		BinaryPrimitives.WriteUInt32BigEndian(rest, (uint)port);
		rest = WriteString(rest[sizeof(int)..], originator);
		BinaryPrimitives.WriteUInt32BigEndian(rest, 0);
		return data;
	}

	private static Span<byte> WriteString(Span<byte> destination, ReadOnlySpan<byte> value)
	{
		BinaryPrimitives.WriteInt32BigEndian(destination, value.Length);
		value.CopyTo(destination[sizeof(int)..]);
		return destination[(sizeof(int) + value.Length)..];
	}
}
