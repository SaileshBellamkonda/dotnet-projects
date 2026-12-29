// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Threading.Channels;

namespace GoldBull.Ssh.Server.Policy.Doubles;

/// <summary>An in-memory listener whose clients connect from the addresses the test chooses.</summary>
internal sealed class SourceListener : ISshServerListener, ISshServerListenerFactory
{
	private readonly Channel<InMemoryCarrier> _queue = Channel.CreateUnbounded<InMemoryCarrier>();

	public EndPoint? LocalEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 22);

	/// <summary>Connects from <paramref name="address"/>, <c>192.0.2.7</c> by default, and returns the client end.</summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server owns its end and the caller the other.")]
	public InMemoryCarrier Connect(string address = "192.0.2.7")
	{
		(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair(
			clientEndPoint: new IPEndPoint(IPAddress.Parse(address), 50000),
			serverEndPoint: LocalEndPoint);
		_queue.Writer.TryWrite(server);

		return client;
	}

	public ValueTask<ISshServerListener> ListenAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult<ISshServerListener>(this);

	public async ValueTask<ISshCarrier> AcceptAsync(CancellationToken cancellationToken = default)
	{
		try
		{
			return await _queue.Reader.ReadAsync(cancellationToken);
		}
		catch (ChannelClosedException)
		{
			throw new ObjectDisposedException(nameof(SourceListener));
		}
	}

	public ValueTask DisposeAsync()
	{
		_queue.Writer.TryComplete();

		return ValueTask.CompletedTask;
	}
}
