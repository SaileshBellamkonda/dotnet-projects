// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;

using GoldBull.NetTiller.Protocol.Snmp.Codec;
using GoldBull.NetTiller.Protocol.Snmp.Loopback;

namespace GoldBull.NetTiller.Protocol.Snmp.Transport;

/// <summary>
/// Tests of the UDP exchange against the loopback agent. The exchange knows no PDU, so a request here is one octet that names the operation and the four octets of the request identifier, and the agent echoes it.
/// </summary>
/// <remarks>Timeouts run on a manual clock, which a test advances once the agent has the transmission whose time is to end.</remarks>
public sealed class UdpExchangeTests
{
	private static readonly TimeSpan _attempt = TimeSpan.FromSeconds(5);

	// Real time, only so that a broken exchange fails the test instead of hanging it.
	private static readonly TimeSpan _limit = TimeSpan.FromSeconds(10);

	private readonly ManualTimeProvider _time = new();

	private static byte[] Echo(ReadOnlyMemory<byte> request) => request.ToArray();

	private static int IdOf(ReadOnlyMemory<byte> datagram) => BinaryPrimitives.ReadInt32BigEndian(datagram.Span[1..]);

	private static Func<int, ReadOnlyMemory<byte>> Request(byte operation) => id =>
	{
		byte[] datagram = new byte[5];
		datagram[0] = operation;
		BinaryPrimitives.WriteInt32BigEndian(datagram.AsSpan(1), id);
		return datagram;
	};

	private static Func<ReadOnlyMemory<byte>, IReadOnlyList<int>, bool> Answers(byte operation) =>
		(datagram, ids) => datagram.Length == 5 && datagram.Span[0] == operation && ids.Contains(IdOf(datagram));

	// The lease of these exchanges is lost only when the test run is cancelled.
	private UdpSnmpExchange Exchange(IPEndPoint agent, SnmpLimits? limits = null) => new(agent, _attempt, limits ?? new(), _time, TestContext.Current.CancellationToken);

	private static Task<ReadOnlyMemory<byte>> Run(UdpSnmpExchange exchange, byte operation = 1, int retries = 2) =>
		exchange.ExchangeAsync(Request(operation), Answers(operation), retries, TestContext.Current.CancellationToken);

	private static Task<ReadOnlyMemory<byte>> Within(Task<ReadOnlyMemory<byte>> task) => task.WaitAsync(_limit, TestContext.Current.CancellationToken);

	private static async Task Dropped(UdpSnmpExchange exchange, int count)
	{
		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		timeout.CancelAfter(_limit);
		while (exchange.DatagramsDropped < count)
		{
			await Task.Delay(10, timeout.Token);
		}
	}

	private static Task Handled(LoopbackSnmpAgent agent, int count) =>
		agent.WaitForHandledAsync(count, TestContext.Current.CancellationToken).WaitAsync(_limit, TestContext.Current.CancellationToken);

	[Fact]
	public async Task AReply_ToTheFirstTransmission_IsReturned()
	{
		await using LoopbackSnmpAgent agent = new(Echo, _time);
		await using UdpSnmpExchange exchange = Exchange(agent.EndPoint);

		ReadOnlyMemory<byte> reply = await Within(Run(exchange));

		Assert.Equal(Assert.Single(agent.Datagrams), reply.ToArray());
		Assert.InRange(IdOf(reply), 0, int.MaxValue);
	}

	// RFC 3414 section 11.1: a new request identifier for every transmission.
	[Fact]
	public async Task ALostReply_IsRetried_WithANewRequestIdentifier()
	{
		await using LoopbackSnmpAgent agent = new(Echo, _time);
		agent.Faults.DropNext(1);
		await using UdpSnmpExchange exchange = Exchange(agent.EndPoint);

		Task<ReadOnlyMemory<byte>> task = Run(exchange);
		await Handled(agent, 1);
		_time.Advance(_attempt);
		ReadOnlyMemory<byte> reply = await Within(task);

		Assert.Equal(2, agent.RequestsSeen);
		Assert.NotEqual(IdOf(agent.Datagrams[0]), IdOf(reply));
		Assert.Equal(IdOf(agent.Datagrams[1]), IdOf(reply));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(2)]
	public async Task NoReply_TimesOut_AfterEveryTransmission(int retries)
	{
		await using LoopbackSnmpAgent agent = new(timeProvider: _time);
		await using UdpSnmpExchange exchange = Exchange(agent.EndPoint);

		Task<ReadOnlyMemory<byte>> task = Run(exchange, retries: retries);
		for (int transmission = 1; transmission <= retries + 1; transmission++)
		{
			await Handled(agent, transmission);
			_time.Advance(_attempt);
		}

		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => Within(task));
		Assert.Equal(retries + 1, agent.RequestsSeen);
	}

	[Fact]
	public async Task ALateReply_ToAnEarlierTransmission_IsAccepted()
	{
		int requests = 0;
		await using LoopbackSnmpAgent agent = new(request => Interlocked.Increment(ref requests) == 1 ? request.ToArray() : null, _time);
		agent.Faults.DelayNext(_attempt * 1.5);
		await using UdpSnmpExchange exchange = Exchange(agent.EndPoint);

		Task<ReadOnlyMemory<byte>> task = Run(exchange);
		await Handled(agent, 1);
		_time.Advance(_attempt);
		await Handled(agent, 2);
		_time.Advance(_attempt / 2);

		Assert.Equal(IdOf(agent.Datagrams[0]), IdOf(await Within(task)));
	}

	[Fact]
	public async Task ADuplicateReply_IsDroppedByTheNextOperation()
	{
		await using LoopbackSnmpAgent agent = new(Echo, _time);
		agent.Faults.DuplicateNext();
		await using UdpSnmpExchange exchange = Exchange(agent.EndPoint);

		_ = await Within(Run(exchange, operation: 1));
		ReadOnlyMemory<byte> second = await Within(Run(exchange, operation: 2));

		Assert.Equal(2, second.Span[0]);
		Assert.Equal(1, exchange.DatagramsDropped);
	}

	[Fact]
	public async Task SwappedReplies_ReachTheOperationsTheyAnswer()
	{
		await using LoopbackSnmpAgent agent = new(Echo, _time);
		agent.Faults.SwapNext();
		await using UdpSnmpExchange exchange = Exchange(agent.EndPoint);

		Task<ReadOnlyMemory<byte>> first = Run(exchange, operation: 1);
		await Handled(agent, 1);
		Task<ReadOnlyMemory<byte>> second = Run(exchange, operation: 2);

		Assert.Equal(1, (await Within(first)).Span[0]);
		Assert.Equal(2, (await Within(second)).Span[0]);
	}

	// Only the address and port that were asked may answer.
	[Fact]
	public async Task AReply_FromAnotherPort_IsNotAccepted()
	{
		await using LoopbackSnmpAgent agent = new(Echo, _time);
		agent.Faults.FromAnotherPortNext();
		await using UdpSnmpExchange exchange = Exchange(agent.EndPoint);

		Task<ReadOnlyMemory<byte>> task = Run(exchange);
		await Handled(agent, 1);
		_time.Advance(_attempt);

		ReadOnlyMemory<byte> reply = await Within(task);

		// Read the datagrams only now: the second one need not have arrived before the answer to it did.
		Assert.Equal(2, agent.RequestsSeen);
		Assert.Equal(IdOf(agent.Datagrams[1]), IdOf(reply));
	}

	[Fact]
	public async Task Garbage_IsSkipped_AndCounted()
	{
		await using LoopbackSnmpAgent agent = new(Echo, _time);
		agent.Faults.GarbageNext();
		await using UdpSnmpExchange exchange = Exchange(agent.EndPoint);

		Task<ReadOnlyMemory<byte>> task = Run(exchange);
		await Handled(agent, 1);
		_time.Advance(_attempt);
		ReadOnlyMemory<byte> reply = await Within(task);

		Assert.Equal(IdOf(agent.Datagrams[^1]), IdOf(reply));
		Assert.Equal(1, exchange.DatagramsDropped);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Cancellation_OrALostLease_EndsTheWait_AndDisposalFreesThePort(bool lease)
	{
		await using LoopbackSnmpAgent agent = new(timeProvider: _time);
		using CancellationTokenSource cancel = new();
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		await using UdpSnmpExchange exchange = new(agent.EndPoint, _attempt, new(), _time, lease ? cancel.Token : TestContext.Current.CancellationToken);

		Task<ReadOnlyMemory<byte>> task = exchange.ExchangeAsync(Request(1), Answers(1), retries: 2, lease ? caller.Token : cancel.Token);
		await Handled(agent, 1);
		await cancel.CancelAsync();

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Within(task));
		IPEndPoint local = exchange.LocalEndPoint;
		await exchange.DisposeAsync();
		await exchange.DisposeAsync();
		using Socket next = new(local.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
		next.Bind(local);
	}

	// One octet over the limit fills the buffer; far over it, Windows reports an error where Linux cuts the datagram.
	[Theory]
	[InlineData(65)]
	[InlineData(2000)]
	public async Task ADatagram_OverTheReceiveLimit_IsDropped_AndTheTimeoutSaysSo(int length)
	{
		await using LoopbackSnmpAgent agent = new(_ => new byte[length], _time);
		await using UdpSnmpExchange exchange = Exchange(agent.EndPoint, new SnmpLimits { MaxReceiveSize = 64 });

		Task<ReadOnlyMemory<byte>> task = Run(exchange, retries: 0);
		await Dropped(exchange, 1);
		_time.Advance(_attempt);

		DeviceReadTimeoutException failure = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => Within(task));
		Assert.Contains("receive limit", failure.Message, StringComparison.Ordinal);
	}

	// The connected socket lets no other sender through, so the exchange's own check is tried directly.
	[Fact]
	public async Task ADatagram_OfAnotherSender_IsDropped_ThoughItWouldMatch()
	{
		await using LoopbackSnmpAgent agent = new(timeProvider: _time);
		await using UdpSnmpExchange exchange = Exchange(agent.EndPoint);
		Task<ReadOnlyMemory<byte>> task = Run(exchange);
		await Handled(agent, 1);
		ReadOnlyMemory<byte> answer = agent.Datagrams[0];

		exchange.Receive(new IPEndPoint(IPAddress.Loopback, agent.EndPoint.Port == 1 ? 2 : 1).Serialize(), answer);

		Assert.False(task.IsCompleted);
		Assert.Equal(1, exchange.DatagramsDropped);
		exchange.Receive(agent.EndPoint.Serialize(), answer);
		Assert.Equal(answer.ToArray(), (await Within(task)).ToArray());
	}

	[Fact]
	public async Task AMatcherThatThrows_EndsItsOperationOnly()
	{
		await using LoopbackSnmpAgent agent = new(Echo, _time);
		await using UdpSnmpExchange exchange = Exchange(agent.EndPoint);

		Task<ReadOnlyMemory<byte>> failing = exchange.ExchangeAsync(Request(1), static (_, _) => throw new InvalidOperationException("matcher"), retries: 0, TestContext.Current.CancellationToken);

		_ = await Assert.ThrowsAsync<InvalidOperationException>(() => Within(failing));
		Assert.Equal(2, (await Within(Run(exchange, operation: 2))).Span[0]);
	}

	[Theory]
	[InlineData(-1)]
	[InlineData(6)]
	public async Task Retries_OutOfRange_AreRefused_BeforeAnythingIsSent(int retries)
	{
		await using LoopbackSnmpAgent agent = new(Echo, _time);
		await using UdpSnmpExchange exchange = Exchange(agent.EndPoint);

		_ = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Within(Run(exchange, retries: retries)));
		Assert.Equal(0, agent.RequestsSeen);
	}

	[Fact]
	public async Task NothingListening_IsAConnectionFailure()
	{
		IPEndPoint closed;
		using (Socket free = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
		{
			free.Bind(new IPEndPoint(IPAddress.Loopback, 0));
			closed = (IPEndPoint)free.LocalEndPoint!; // a bound socket has one
		}

		await using UdpSnmpExchange exchange = Exchange(closed);

		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => Within(Run(exchange)));
	}
}
