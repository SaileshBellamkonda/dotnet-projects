// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Threading.Channels;

namespace GoldBull.Ssh.Server.Doubles;

/// <summary>A listener that hands out the in-memory carriers a test connects, in the order they were made.</summary>
internal sealed class QueueListener : ISshServerListenerFactory, ISshServerListener
{
	private readonly Channel<(ISshCarrier? Carrier, Exception? Error)> _queue = Channel.CreateUnbounded<(ISshCarrier?, Exception?)>();
	private readonly TaskCompletionSource _disposed = new(TaskCreationOptions.RunContinuationsAsynchronously);

	public EndPoint? LocalEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 22);

	/// <summary>Gets a task that completes when the server has disposed the listener.</summary>
	public Task Disposed => _disposed.Task;

	/// <summary>Makes a carrier pair, gives the server end to the next accept and returns the client end.</summary>
	/// <param name="from">The address the server sees for the client.</param>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server owns its end and the caller the other.")]
	public InMemoryCarrier Connect(IPEndPoint? from = null)
	{
		(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair(clientEndPoint: from, serverEndPoint: LocalEndPoint);
		_queue.Writer.TryWrite((server, null));

		return client;
	}

	/// <summary>Gives <paramref name="server"/> to the next accept.</summary>
	public void Hand(ISshCarrier server) => _queue.Writer.TryWrite((server, null));

	/// <summary>Makes the next accept fail with <paramref name="error"/>.</summary>
	public void Fail(Exception error) => _queue.Writer.TryWrite((null, error));

	public ValueTask<ISshServerListener> ListenAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult<ISshServerListener>(this);

	public async ValueTask<ISshCarrier> AcceptAsync(CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposed.Task.IsCompleted, this);

		try
		{
			(ISshCarrier? carrier, Exception? error) = await _queue.Reader.ReadAsync(cancellationToken);

			return carrier ?? throw error!;
		}
		catch (ChannelClosedException)
		{
			throw new ObjectDisposedException(nameof(QueueListener));
		}
	}

	public ValueTask DisposeAsync()
	{
		_queue.Writer.TryComplete();
		_disposed.TrySetResult();

		return ValueTask.CompletedTask;
	}
}
