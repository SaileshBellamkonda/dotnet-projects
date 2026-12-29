// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net;
using System.Threading.Channels;

namespace GoldBull.Ssh.Tunnels.Tcp.Doubles;

/// <summary>Accepts every channel of one type and records its data.</summary>
internal sealed class ChannelRecorder(string channelType) : ISshChannelHandler
{
	private readonly Channel<ReadOnlyMemory<byte>> _opens = System.Threading.Channels.Channel.CreateUnbounded<ReadOnlyMemory<byte>>();
	private int _count;

	public string ChannelType => channelType;

	public int Count => Volatile.Read(ref _count);

	public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
	{
		ReadOnlyMemory<byte> data = request.Data.ToArray();
		Interlocked.Increment(ref _count);
		await request.AcceptAsync(cancellationToken: cancellationToken);
		_opens.Writer.TryWrite(data);
	}

	public ValueTask<ReadOnlyMemory<byte>> NextAsync(CancellationToken cancellationToken) => _opens.Reader.ReadAsync(cancellationToken);
}

/// <summary>Records one kind of global request and answers it.</summary>
internal sealed class RequestRecorder(string requestName, Func<SshRequest, Task<SshRequestReply>> answer) : ISshGlobalRequestHandler
{
	private readonly Channel<SshRequest> _requests = System.Threading.Channels.Channel.CreateUnbounded<SshRequest>();

	public string RequestName => requestName;

	public async ValueTask<SshRequestReply> HandleAsync(ISshConnection connection, SshRequest request, CancellationToken cancellationToken = default)
	{
		_requests.Writer.TryWrite(request with { Data = request.Data.ToArray() });

		return await answer(request);
	}

	public ValueTask<SshRequest> NextAsync(CancellationToken cancellationToken) => _requests.Reader.ReadAsync(cancellationToken);

	/// <summary>Accepts <c>tcpip-forward</c>; the reply names <paramref name="allocated"/> when port 0 was asked for.</summary>
	public static RequestRecorder Listening(int allocated = 40000) => new("tcpip-forward", request =>
	{
		PeerDataReader reader = new(request.Data);
		reader.ReadString();
		byte[] data = reader.ReadUInt32() == 0 ? new PeerDataWriter().WriteUInt32((uint)allocated).ToArray() : [];

		return Task.FromResult(new SshRequestReply(Succeeded: true, data));
	});

	/// <summary>Accepts <c>cancel-tcpip-forward</c> once <paramref name="release"/> has completed.</summary>
	public static RequestRecorder Cancelling(Task? release = null) => new("cancel-tcpip-forward", async _ =>
	{
		await (release ?? Task.CompletedTask);

		return new SshRequestReply(Succeeded: true, default);
	});
}

/// <summary>A jump host's <c>direct-tcpip</c>: carries the bytes to another server and keeps what it saw of them.</summary>
internal sealed class RelayHandler(Func<string, ISshCarrierConnector> next) : ISshChannelHandler
{
	// One queue for each direction: the two pumps run at once, and one queue would interleave what each sent.
	private readonly ConcurrentQueue<byte> _sent = new();
	private readonly ConcurrentQueue<byte> _received = new();

	public string ChannelType => "direct-tcpip";

	/// <summary>Gets every byte that went through: what was sent on to the next server, then what came back.</summary>
	public byte[] Seen => [.. _sent, .. _received];

	public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
	{
		SshForwardingEndpoint target = Wire.ReadOpen(request.Data).Target;
		await using ISshCarrier carrier = await next(target.Address).ConnectAsync(new DnsEndPoint(target.Address, target.Port), cancellationToken);
		ISshChannel channel = await request.AcceptAsync(cancellationToken: cancellationToken);

		// The channel is closed when the handler completes, so it waits for both directions to end. When the connection
		// ends, the link to the next server is dropped, as a jump host drops it.
		await Task.WhenAll(PumpAsync(channel, carrier, _sent), PumpAsync(carrier, channel, _received)).WaitAsync(cancellationToken);
	}

	private static async Task PumpAsync(ISshDuplex source, ISshDuplex destination, ConcurrentQueue<byte> seen)
	{
		byte[] buffer = new byte[4096];
		int read;

		while ((read = await source.Stream.ReadAsync(buffer)) > 0)
		{
			foreach (byte value in buffer.AsSpan(0, read))
			{
				seen.Enqueue(value);
			}

			await destination.Stream.WriteAsync(buffer.AsMemory(0, read));
			await destination.Stream.FlushAsync();
		}

		await destination.CompleteWritesAsync();
	}
}

/// <summary>A connector that reaches the named servers only and records every attempt.</summary>
internal sealed class HostConnector(params PeerHost[] reachable) : ISshCarrierConnector
{
	public ConcurrentQueue<string> Attempts { get; } = new();

	public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default)
	{
		string host = ((DnsEndPoint)target).Host;
		Attempts.Enqueue(host);

		PeerHost peer = reachable.SingleOrDefault(candidate => candidate.HostName == host)
			?? throw new SshCarrierException($"No route to {host}.");

		return peer.Connector.ConnectAsync(target, cancellationToken);
	}
}
