// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net;

namespace GoldBull.Ssh.Carriers.CallHome.Doubles;

/// <summary>The way out of a caller: it keeps the time of every call and refuses or connects as told.</summary>
internal sealed class DialDouble(TimeProvider time) : ISshCarrierConnector
{
	private int _calls;

	/// <summary>Gets when each call was made.</summary>
	public ConcurrentQueue<DateTimeOffset> Calls { get; } = new();

	/// <summary>Gets the called end of every connection that was made.</summary>
	public ConcurrentQueue<InMemoryCarrier> Reached { get; } = new();

	/// <summary>Gets or sets which calls connect, counted from 1; none by default.</summary>
	public Func<int, bool> Connects { get; set; } = static _ => false;

	/// <summary>Gets or sets a value indicating whether a call never ends, its token or not.</summary>
	public bool Hangs { get; set; }

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns its end and the test the other.")]
	public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default)
	{
		int call = Interlocked.Increment(ref _calls);
		Calls.Enqueue(time.GetUtcNow());

		if (Hangs)
		{
			return new ValueTask<ISshCarrier>(new TaskCompletionSource<ISshCarrier>().Task);
		}

		if (!Connects(call))
		{
			throw new SshCarrierException("Nothing listens there.");
		}

		(InMemoryCarrier caller, InMemoryCarrier called) = InMemoryCarrier.CreatePair();
		Reached.Enqueue(called);

		return ValueTask.FromResult<ISshCarrier>(caller);
	}
}

/// <summary>A served connection that records the keepalives and answers them or stays silent.</summary>
internal sealed class ServedConnection(bool answers) : ISshConnection
{
	private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly TaskCompletionSource<SshRequest> _first = new(TaskCreationOptions.RunContinuationsAsynchronously);

	public ConcurrentQueue<SshRequest> Requests { get; } = new();

	public Task<SshRequest> FirstRequest => _first.Task;

	public bool IsClosed => _closed.Task.IsCompleted;

	public bool IsServer => true;

	public string? UserName => "tester";

	public ReadOnlyMemory<byte> SessionId => new byte[32];

	public SshNegotiatedAlgorithms Algorithms => throw new NotSupportedException();

	public IReadOnlyDictionary<string, ReadOnlyMemory<byte>> PeerExtensions => new Dictionary<string, ReadOnlyMemory<byte>>();

	public Task Closed => _closed.Task;

	/// <summary>Ends the connection, as a lost network does.</summary>
	public void Drop() => _closed.TrySetResult();

	public ValueTask<ISshChannel> OpenChannelAsync(string channelType, SshChannelOptions? options = null, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException();

	public async ValueTask<SshRequestReply> SendGlobalRequestAsync(SshRequest request, CancellationToken cancellationToken = default)
	{
		Requests.Enqueue(request);
		_first.TrySetResult(request);

		if (!answers)
		{
			await _closed.Task.WaitAsync(cancellationToken);

			throw new SshDisconnectedException("The connection ended.");
		}

		return new SshRequestReply(Succeeded: false, default);
	}

	public ValueTask RequestKeyExchangeAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

	public ValueTask DisconnectAsync(SshDisconnectReason reason = SshDisconnectReason.ByApplication, string? description = null, CancellationToken cancellationToken = default)
	{
		Drop();

		return ValueTask.CompletedTask;
	}

	public ValueTask DisposeAsync()
	{
		Drop();

		return ValueTask.CompletedTask;
	}
}
