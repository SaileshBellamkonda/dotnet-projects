// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net.WebSockets;
using System.Security.Cryptography;

using GoldBull.Ssh.Carriers.WebSocket.Doubles;

using RawSocket = System.Net.WebSockets.WebSocket;

namespace GoldBull.Ssh.Carriers.WebSocket;

/// <content>The bounds of messages, the states of the stream and what a server takes.</content>
public sealed partial class WebSocketCarrierTests
{
	private const int KIB = 1024;

	[Theory]
	[InlineData(SshWebSocketCarrier.SUB_PROTOCOL, null, null, true)]
	[InlineData("chat, " + SshWebSocketCarrier.SUB_PROTOCOL, null, null, true)]
	[InlineData("chat", null, null, false)]
	[InlineData("SSH.PLACEHOLDER.INVALID", null, null, false)]
	[InlineData("", null, null, false)]
	[InlineData(SshWebSocketCarrier.SUB_PROTOCOL, "https://app.example", null, false)]
	[InlineData(SshWebSocketCarrier.SUB_PROTOCOL, "https://app.example", "https://APP.example", true)]
	[InlineData(SshWebSocketCarrier.SUB_PROTOCOL, "https://app.example.evil.example", "https://app.example", false)]
	[InlineData(SshWebSocketCarrier.SUB_PROTOCOL, "http://app.example", "https://app.example", false)]
	[InlineData(SshWebSocketCarrier.SUB_PROTOCOL, "null", "https://app.example", false)]
	[InlineData(SshWebSocketCarrier.SUB_PROTOCOL, "", "https://app.example", false)]
	[InlineData("chat", "https://app.example", "https://app.example", false)]
	[Trait("Case", "TC-CARRIER-012")]
	public void Upgrade_IsTakenForTheSubProtocolAndAnOriginThatIsAllowed(string requested, string? origin, string? allowed, bool taken) =>
		Assert.Equal(taken, SshWebSocketCarrier.AcceptsUpgrade([requested], origin, allowed is null ? null : [allowed]));

	[Theory]
	[InlineData(null)]
	[InlineData("chat")]
	[Trait("Case", "TC-CARRIER-012")]
	public void SocketThatSpeaksAnotherSubProtocol_IsNotTaken(string? subProtocol)
	{
		(InMemoryCarrier client, _) = InMemoryCarrier.CreatePair();
		using RawSocket socket = WebSocketRelay.Create(client.Stream, isServer: true, subProtocol);

		Assert.Throws<ArgumentException>(() => new SshWebSocketCarrier(socket));
		Assert.Throws<ArgumentNullException>(() => new SshWebSocketCarrier(null!));
		Assert.Equal(WebSocketState.Open, socket.State);
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-012")]
	public async Task LargeWrite_GoesInMessagesOfABoundedSize()
	{
		(SshWebSocketCarrier carrier, RawSocket peer) = Open();
		await using SshWebSocketCarrier owned = carrier;
		byte[] sent = new byte[(100 * KIB) + 1];
		RandomNumberGenerator.Fill(sent);

		Task write = carrier.Stream.WriteAsync(sent, Token).AsTask();
		(List<int> messages, byte[] received) = await ReceiveMessagesAsync(peer, sent.Length);
		await write;

		Assert.Equal([32 * KIB, 32 * KIB, 32 * KIB, (4 * KIB) + 1], messages);
		Assert.Equal(sent, received);
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-012")]
	public async Task EmptyMessagesAndWrites_AreNoEndOfTheStream()
	{
		(SshWebSocketCarrier carrier, RawSocket peer) = Open();
		await using SshWebSocketCarrier owned = carrier;
		await carrier.Stream.WriteAsync(ReadOnlyMemory<byte>.Empty, Token);
		await carrier.Stream.WriteAsync(new byte[] { 9 }, Token);
		ValueWebSocketReceiveResult first = await peer.ReceiveAsync(new byte[8].AsMemory(), Token);

		await peer.SendAsync(Array.Empty<byte>(), WebSocketMessageType.Binary, endOfMessage: true, Token);
		await peer.SendAsync(new byte[] { 1 }, WebSocketMessageType.Binary, endOfMessage: true, Token);
		byte[] data = new byte[8];

		Assert.Equal(1, first.Count);
		Assert.Equal(1, await carrier.Stream.ReadAsync(data, Token));
		Assert.Equal(1, data[0]);
	}

	[Theory]
	[InlineData(0, true)]
	[InlineData(1, false)]
	[Trait("Case", "TC-CARRIER-014")]
	[SuppressMessage("Reliability", "CA2025:Ensure tasks using IDisposable instances complete before the instances are disposed", Justification = "The send is awaited before the test ends.")]
	public async Task MessageAboveTheLimit_ClosesTheCarrier(int beyond, bool taken)
	{
		(SshWebSocketCarrier carrier, RawSocket peer) = Open();
		await using SshWebSocketCarrier owned = carrier;
		byte[] message = new byte[SshWebSocketCarrier.MAXIMUM_MESSAGE_LENGTH + beyond];

		// The length counts over the fragments of a message.
		Task send = SendInFragmentsAsync(peer, message, Token);
		Task<ValueWebSocketReceiveResult> answer = peer.ReceiveAsync(new byte[16].AsMemory(), Token).AsTask();
		byte[] buffer = new byte[64 * KIB];

		if (taken)
		{
			await carrier.Stream.ReadExactlyAsync(new byte[message.Length], Token);
		}
		else
		{
			await Assert.ThrowsAnyAsync<IOException>(async () =>
			{
				while (await carrier.Stream.ReadAsync(buffer, Token) > 0)
				{
				}
			});
			Assert.Equal(WebSocketMessageType.Close, (await answer).MessageType);
			Assert.Equal(WebSocketCloseStatus.MessageTooBig, peer.CloseStatus);

			// What is left of the message has nowhere to go once the carrier is closed.
			await carrier.DisposeAsync();
		}

		await send;
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-015")]
	public async Task CompletedWrites_SendNoCloseSinceThatWouldEndBothDirections()
	{
		(SshWebSocketCarrier carrier, RawSocket peer) = Open();
		await using SshWebSocketCarrier owned = carrier;
		Task<ValueWebSocketReceiveResult> received = peer.ReceiveAsync(new byte[16].AsMemory(), Token).AsTask();

		await carrier.CompleteWritesAsync(Token);
		await peer.SendAsync(new byte[] { 5 }, WebSocketMessageType.Binary, endOfMessage: true, Token);
		byte[] data = new byte[8];

		Assert.Equal(1, await carrier.Stream.ReadAsync(data, Token));
		Assert.False(received.IsCompleted);
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-003")]
	public async Task CancelledRead_LeavesTheSocketUsable()
	{
		(SshWebSocketCarrier carrier, RawSocket peer) = Open();
		await using SshWebSocketCarrier owned = carrier;
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
		byte[] data = new byte[8];
		Task<int> pending = carrier.Stream.ReadAsync(data, cancel.Token).AsTask();

		await cancel.CancelAsync();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
		await peer.SendAsync(new byte[] { 3, 4 }, WebSocketMessageType.Binary, endOfMessage: true, Token);
		await carrier.Stream.ReadExactlyAsync(data.AsMemory(0, 2), Token);
		await carrier.Stream.WriteAsync(new byte[] { 5 }, Token);

		Assert.Equal([3, 4], data[..2]);
		Assert.Equal(1, (await peer.ReceiveAsync(new byte[8].AsMemory(), Token)).Count);
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-003")]
	public async Task ConnectionThatIsLost_IsADisconnect()
	{
		(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair();
		await using SshWebSocketCarrier carrier = new(WebSocketRelay.Create(client.Stream, isServer: false));
		Task<int> pending = carrier.Stream.ReadAsync(new byte[8], Token).AsTask();

		server.Abort();

		SshDisconnectedException read = await Assert.ThrowsAsync<SshDisconnectedException>(() => pending);
		SshDisconnectedException written = await Assert.ThrowsAsync<SshDisconnectedException>(
			() => carrier.Stream.WriteAsync(new byte[1], Token).AsTask());
		await Assert.ThrowsAsync<SshDisconnectedException>(() => carrier.Stream.ReadAsync(new byte[8], Token).AsTask());

		Assert.Equal(SshDisconnectReason.ConnectionLost, read.DisconnectReason);
		Assert.Equal(SshDisconnectReason.ConnectionLost, written.DisconnectReason);
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-015")]
	public async Task Disposal_ClosesTheSocketAndRefusesFurtherUse()
	{
		(SshWebSocketCarrier carrier, RawSocket peer) = Open();
		Stream stream = carrier.Stream;
		Task<int> pending = stream.ReadAsync(new byte[8], Token).AsTask();
		Task<WebSocketMessageType> peerSide = AnswerCloseAsync(peer);

		await carrier.DisposeAsync();
		await carrier.DisposeAsync();

		Assert.Equal(WebSocketMessageType.Close, await peerSide);
		Assert.Equal(WebSocketCloseStatus.NormalClosure, peer.CloseStatus);
		await Assert.ThrowsAsync<ObjectDisposedException>(() => pending);
		await Assert.ThrowsAsync<ObjectDisposedException>(() => stream.ReadAsync(new byte[8], Token).AsTask());
		await Assert.ThrowsAsync<ObjectDisposedException>(() => stream.WriteAsync(new byte[1], Token).AsTask());
		await Assert.ThrowsAsync<ObjectDisposedException>(() => carrier.CompleteWritesAsync(Token).AsTask());
	}

	private async Task<WebSocketMessageType> AnswerCloseAsync(RawSocket peer)
	{
		WebSocketMessageType type = (await peer.ReceiveAsync(new byte[16].AsMemory(), Token)).MessageType;
		await peer.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, statusDescription: null, Token);

		return type;
	}

	private static async Task SendInFragmentsAsync(RawSocket socket, byte[] message, CancellationToken cancellationToken)
	{
		try
		{
			for (int sent = 0; sent < message.Length; sent += 100 * KIB)
			{
				int count = Math.Min(100 * KIB, message.Length - sent);
				await socket.SendAsync(message.AsMemory(sent, count), WebSocketMessageType.Binary, sent + count == message.Length, cancellationToken);
			}
		}
		catch (WebSocketException)
		{
			// The other end closed before it took everything.
		}
	}

	private async Task<(List<int> Messages, byte[] Data)> ReceiveMessagesAsync(RawSocket socket, int length)
	{
		List<int> messages = [];
		byte[] data = new byte[length];
		int received = 0;
		int message = 0;

		while (received < length)
		{
			ValueWebSocketReceiveResult result = await socket.ReceiveAsync(data.AsMemory(received), Token);
			Assert.Equal(WebSocketMessageType.Binary, result.MessageType);
			received += result.Count;
			message += result.Count;

			if (result.EndOfMessage)
			{
				messages.Add(message);
				message = 0;
			}
		}

		return (messages, data);
	}
}
