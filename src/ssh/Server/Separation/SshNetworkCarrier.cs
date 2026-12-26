// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>The client's socket as a network process got it from the server.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshNetworkCarrier : ISshCarrier
{
	private readonly Socket _socket;
	private readonly NetworkStream _stream;

	/// <summary>Initializes a new instance of the <see cref="SshNetworkCarrier"/> class.</summary>
	/// <param name="socket">The socket, which this owns.</param>
	/// <param name="remoteEndPoint">The client, as the server named it.</param>
	/// <param name="localEndPoint">What the client connected to.</param>
	public SshNetworkCarrier(Socket socket, EndPoint? remoteEndPoint, EndPoint? localEndPoint)
	{
		_socket = socket;

		if (socket.ProtocolType == ProtocolType.Tcp)
		{
			socket.NoDelay = true;
		}

		_stream = new NetworkStream(socket, ownsSocket: true);
		RemoteEndPoint = remoteEndPoint;
		LocalEndPoint = localEndPoint;
	}

	public Stream Stream => _stream;

	public EndPoint? RemoteEndPoint { get; }

	public EndPoint? LocalEndPoint { get; }

	public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		_socket.Shutdown(SocketShutdown.Send);

		return ValueTask.CompletedTask;
	}

	public ValueTask DisposeAsync() => _stream.DisposeAsync();
}
