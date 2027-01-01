// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

namespace GoldBull.NetTiller.Protocol.Snmp.Loopback;

/// <summary>
/// Tests of the loopback agent double. The socket agent knows nothing of SNMP, so the datagrams in this part are arbitrary bytes; the version 3 engine is tested in its own part.
/// </summary>
/// <remarks>
/// "Nothing else arrived" is never proved by waiting: the tests send a later reply and check that it is the next one the client reads, or check the client's buffer while the manual clock stands still.
/// </remarks>
public sealed partial class LoopbackSnmpAgentTests
{
	private static readonly TimeSpan _limit = TimeSpan.FromSeconds(10);

	private static byte[] Echo(ReadOnlyMemory<byte> request) => request.ToArray();

	private static Socket Client()
	{
		Socket client = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
		client.Bind(new IPEndPoint(IPAddress.Loopback, 0));
		return client;
	}

	private static async Task SendAsync(Socket client, LoopbackSnmpAgent agent, params byte[] datagram) =>
		_ = await client.SendToAsync(datagram, SocketFlags.None, agent.EndPoint, TestContext.Current.CancellationToken);

	private static async Task<(byte[] Data, int SourcePort)> ReceiveAsync(Socket client)
	{
		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		timeout.CancelAfter(_limit);
		byte[] buffer = new byte[2048];
		SocketReceiveFromResult result = await client.ReceiveFromAsync(buffer, SocketFlags.None, new IPEndPoint(IPAddress.Any, 0), timeout.Token);
		return (buffer[..result.ReceivedBytes], ((IPEndPoint)result.RemoteEndPoint).Port);
	}

	private static Task HandledAsync(LoopbackSnmpAgent agent, int count) =>
		agent.WaitForHandledAsync(count, TestContext.Current.CancellationToken).WaitAsync(_limit, TestContext.Current.CancellationToken);

	[Fact]
	public async Task Receive_CountsRequestsAndBytes_AndKeepsTheDatagrams()
	{
		// Arrange
		await using LoopbackSnmpAgent agent = new();
		using Socket client = Client();
		Assert.Equal(0, agent.RequestsSeen);
		Assert.Equal(0, agent.BytesReceived);

		// Act: bytes above 0x7F must count as one byte each.
		await SendAsync(client, agent, 0x30, 0x80, 0xFF);
		await SendAsync(client, agent, 0x01);
		await HandledAsync(agent, 2);

		// Assert
		Assert.Equal(2, agent.RequestsSeen);
		Assert.Equal(4, agent.BytesReceived);
		Assert.Equal([[0x30, 0x80, 0xFF], [0x01]], agent.Datagrams);
		Assert.True(IPAddress.IsLoopback(agent.EndPoint.Address));
		Assert.NotEqual(0, agent.EndPoint.Port);
	}

	[Fact]
	public async Task Enqueue_AnswersEachRequestWithTheNextEntry_ThenWithTheResponder()
	{
		// Arrange
		await using LoopbackSnmpAgent agent = new(Echo);
		agent.Enqueue([1], [2]);
		agent.Enqueue();
		using Socket client = Client();

		// Act
		await SendAsync(client, agent, 10);
		await SendAsync(client, agent, 11);
		await SendAsync(client, agent, 12);

		// Assert: the empty entry leaves the second request unanswered.
		Assert.Equal([1], (await ReceiveAsync(client)).Data);
		Assert.Equal([2], (await ReceiveAsync(client)).Data);
		(byte[] data, int port) = await ReceiveAsync(client);
		Assert.Equal([12], data);
		Assert.Equal(agent.EndPoint.Port, port);
	}

	[Fact]
	public async Task Reply_GoesOnlyToTheSender()
	{
		// Arrange
		await using LoopbackSnmpAgent agent = new(Echo);
		using Socket first = Client();
		using Socket second = Client();

		// Act
		await SendAsync(first, agent, 1);
		await HandledAsync(agent, 1);
		await SendAsync(second, agent, 2);

		// Assert
		Assert.Equal([1], (await ReceiveAsync(first)).Data);
		Assert.Equal([2], (await ReceiveAsync(second)).Data);
		Assert.Equal(0, first.Available);
		Assert.Equal(0, second.Available);
	}

	[Fact]
	public async Task DropNext_LosesThatManyReplies_AndStillCountsTheRequests()
	{
		// Arrange
		await using LoopbackSnmpAgent agent = new(Echo);
		agent.Faults.DropNext(2);
		using Socket client = Client();

		// Act
		await SendAsync(client, agent, 1);
		await SendAsync(client, agent, 2);
		await SendAsync(client, agent, 3);

		// Assert
		Assert.Equal([3], (await ReceiveAsync(client)).Data);
		Assert.Equal(3, agent.RequestsSeen);
	}

	[Fact]
	public async Task DuplicateNext_SendsTheReplyTwice_Once()
	{
		// Arrange
		await using LoopbackSnmpAgent agent = new(Echo);
		agent.Faults.DuplicateNext();
		using Socket client = Client();

		// Act
		await SendAsync(client, agent, 1);
		await SendAsync(client, agent, 2);

		// Assert
		Assert.Equal([1], (await ReceiveAsync(client)).Data);
		Assert.Equal([1], (await ReceiveAsync(client)).Data);
		Assert.Equal([2], (await ReceiveAsync(client)).Data);
	}

	[Fact]
	public async Task SwapNext_SendsTheFollowingReplyFirst()
	{
		// Arrange
		await using LoopbackSnmpAgent agent = new(Echo);
		agent.Faults.SwapNext();
		using Socket client = Client();

		// Act
		await SendAsync(client, agent, 1);
		await SendAsync(client, agent, 2);

		// Assert
		Assert.Equal([2], (await ReceiveAsync(client)).Data);
		Assert.Equal([1], (await ReceiveAsync(client)).Data);
	}

	[Fact]
	public async Task DelayNext_HoldsTheReplyUntilTheClockReachesTheDelay()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using LoopbackSnmpAgent agent = new(Echo, time);
		agent.Faults.DelayNext(TimeSpan.FromSeconds(2));
		using Socket client = Client();

		// Act
		await SendAsync(client, agent, 1);
		await HandledAsync(agent, 1);
		time.Advance(TimeSpan.FromSeconds(2) - TimeSpan.FromTicks(1));

		// Assert
		Assert.Equal(0, client.Available);
		time.Advance(TimeSpan.FromTicks(1));
		Assert.Equal([1], (await ReceiveAsync(client)).Data);
	}

	[Fact]
	public async Task TruncateNext_CutsTheReplyAtTheByte()
	{
		// Arrange
		await using LoopbackSnmpAgent agent = new(Echo);
		agent.Faults.TruncateNext(2);
		using Socket client = Client();

		// Act
		await SendAsync(client, agent, 1, 2, 3, 4);

		// Assert
		Assert.Equal([1, 2], (await ReceiveAsync(client)).Data);
	}

	[Fact]
	public async Task FromAnotherPortNext_SendsTheReplyFromADifferentSourcePort()
	{
		// Arrange
		await using LoopbackSnmpAgent agent = new(Echo);
		agent.Faults.FromAnotherPortNext();
		using Socket client = Client();

		// Act
		await SendAsync(client, agent, 1);
		await SendAsync(client, agent, 2);
		(byte[] Data, int SourcePort)[] received = [await ReceiveAsync(client), await ReceiveAsync(client)];

		// Assert: two sockets send, so the order of arrival is not fixed; sort by content.
		Array.Sort(received, static (left, right) => left.Data[0].CompareTo(right.Data[0]));
		Assert.Equal([1], received[0].Data);
		Assert.Equal([2], received[1].Data);
		Assert.NotEqual(agent.EndPoint.Port, received[0].SourcePort);
		Assert.Equal(agent.EndPoint.Port, received[1].SourcePort);
	}

	[Fact]
	public async Task GarbageNext_ReplacesTheReply()
	{
		// Arrange
		await using LoopbackSnmpAgent agent = new(Echo);
		agent.Faults.GarbageNext();
		using Socket client = Client();

		// Act
		await SendAsync(client, agent, 1);
		await SendAsync(client, agent, 2);

		// Assert
		Assert.Equal(AgentFaults.Garbage.ToArray(), (await ReceiveAsync(client)).Data);
		Assert.Equal([2], (await ReceiveAsync(client)).Data);
	}

	[Fact]
	public async Task Dispose_FreesThePort_AndDiscardsDelayedReplies()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using LoopbackSnmpAgent agent = new(Echo, time);
		agent.Faults.DelayNext(TimeSpan.FromSeconds(1));
		using Socket client = Client();
		await SendAsync(client, agent, 1);
		await HandledAsync(agent, 1);
		IPEndPoint endPoint = agent.EndPoint;

		// Act
		await agent.DisposeAsync();
		await agent.DisposeAsync();

		// Assert
		Assert.Equal(0, time.LiveTimerCount);
		using Socket next = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
		next.Bind(endPoint);
	}
}
