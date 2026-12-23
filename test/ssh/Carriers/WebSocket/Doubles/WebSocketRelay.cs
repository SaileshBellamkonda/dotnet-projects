// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.WebSockets;

using RawSocket = System.Net.WebSockets.WebSocket;

namespace GoldBull.Ssh.Carriers.WebSocket.Doubles;

/// <summary>
/// The server's side of a WebSocket: carries bytes between the socket and a carrier, in binary messages whose
/// boundaries have nothing to do with the SSH packets.
/// </summary>
internal static class WebSocketRelay
{
	private static readonly int[] Sizes = [1, 7, 4096];

	public static RawSocket Create(Stream stream, bool isServer, string? subProtocol = SshWebSocketCarrier.SUB_PROTOCOL) =>
		RawSocket.CreateFromStream(stream, new WebSocketCreationOptions { IsServer = isServer, SubProtocol = subProtocol });

	public static void Start(RawSocket socket, ISshCarrier link, bool fragmented, CancellationToken cancellationToken)
	{
		_ = SendAsync(socket, link, fragmented, cancellationToken);
		_ = ReceiveAsync(socket, link, cancellationToken);
	}

	private static async Task SendAsync(RawSocket socket, ISshCarrier link, bool fragmented, CancellationToken cancellationToken)
	{
		byte[] buffer = new byte[4096];
		int turn = 0;
		int read;

		while ((read = await link.Stream.ReadAsync(buffer.AsMemory(0, Sizes[turn++ % Sizes.Length]), cancellationToken)) > 0)
		{
			int fragment = fragmented ? 3 : read;

			for (int sent = 0; sent < read; sent += fragment)
			{
				int count = Math.Min(fragment, read - sent);
				await socket.SendAsync(buffer.AsMemory(sent, count), WebSocketMessageType.Binary, sent + count == read, cancellationToken);
			}
		}
	}

	private static async Task ReceiveAsync(RawSocket socket, ISshCarrier link, CancellationToken cancellationToken)
	{
		byte[] buffer = new byte[4096];

		while (true)
		{
			ValueWebSocketReceiveResult result = await socket.ReceiveAsync(buffer.AsMemory(), cancellationToken);

			if (result.MessageType != WebSocketMessageType.Binary)
			{
				break;
			}

			await link.Stream.WriteAsync(buffer.AsMemory(0, result.Count), cancellationToken);
			await link.Stream.FlushAsync(cancellationToken);
		}

		await link.CompleteWritesAsync(cancellationToken);
	}
}
