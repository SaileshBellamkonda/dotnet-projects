// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Protocol.Transport;

// What the reading flow has to send. It never waits for the sending lock or for the carrier: a peer that writes without
// reading would otherwise stop both sides for good. Its writes queue here, in order, and whoever takes the sending lock
// next makes them before anything of its own. Specification: RFC 4253 sections 7.1 and 11.4.
public sealed partial class SshTransport
{
	// Far more than a key exchange or an honest peer's unknown messages leave waiting.
	private const int MAXIMUM_PENDING_WRITES = 1024;

	private readonly ConcurrentQueue<PendingWrite> _pending = new();
	private int _pumping;

	// Set when a queued write failed: what follows it builds on it, so none of that is written.
	private volatile bool _pendingBroken;

	// Makes sure that nothing is queued after the end has dropped the queue.
	private readonly Lock _pendingGate = new();

	/// <summary>Queues a write and returns at once; after the connection has ended it is abandoned at once.</summary>
	/// <param name="write">Makes the write; it runs with the sending lock held.</param>
	/// <param name="abandon">Clears what the write holds when it never runs.</param>
	private void Post(Func<CancellationToken, ValueTask> write, Action? abandon = null)
	{
		bool queued;

		lock (_pendingGate)
		{
			queued = Volatile.Read(ref _end) is null;

			if (queued)
			{
				_pending.Enqueue(new PendingWrite(write, abandon));
			}
		}

		if (!queued)
		{
			abandon?.Invoke();

			return;
		}

		// The write is in the queue, so the end of the connection abandons it like the others.
		if (_pending.Count > MAXIMUM_PENDING_WRITES)
		{
			throw Violation("The peer does not take what it is sent.");
		}

		if (Interlocked.CompareExchange(ref _pumping, 1, 0) == 0)
		{
			// Never on this flow, which has to go on reading.
			_ = Task.Run(PumpAsync);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Nothing observes this task, so whatever stops it ends the connection.")]
	private async Task PumpAsync()
	{
		try
		{
			do
			{
				await EnterSendingAsync(_lifetime.Token).ConfigureAwait(false);
				_sending.Release();
				// A full fence: the queue is read only after the flag is seen as cleared, or a write could be left behind.
				_ = Interlocked.Exchange(ref _pumping, 0);
			}

			// A write queued after the queue was emptied found this pump still marked as running.
			while (!_pendingBroken && Volatile.Read(ref _end) is null && !_pending.IsEmpty && Interlocked.CompareExchange(ref _pumping, 1, 0) == 0);
		}
		catch (Exception exception)
		{
			await EndAsync(exception).ConfigureAwait(false);
		}
	}

	/// <summary>Takes the sending lock and makes the queued writes, which go ahead of anything else.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the lock.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the caller holds the lock.</returns>
	private async ValueTask EnterSendingAsync(CancellationToken cancellationToken)
	{
		await _sending.WaitAsync(cancellationToken).ConfigureAwait(false);
		bool entered = false;

		try
		{
			// Not cancellable by the caller: half a packet would end the connection.
			await WritePendingAsync(ending: false, _lifetime.Token).ConfigureAwait(false);
			entered = true;
		}
		finally
		{
			if (!entered)
			{
				_sending.Release();
			}
		}
	}

	/// <summary>Makes the queued writes. The caller holds the sending lock.</summary>
	/// <param name="ending">Whether this is the flush before the last packet; nothing else is written once the end began.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	private async ValueTask WritePendingAsync(bool ending, CancellationToken cancellationToken)
	{
		while (!_pendingBroken && (ending || Volatile.Read(ref _end) is null) && _pending.TryDequeue(out PendingWrite pending))
		{
			bool written = false;

			try
			{
				await pending.Write(cancellationToken).ConfigureAwait(false);
				written = true;
			}
			finally
			{
				_pendingBroken = !written;
			}
		}
	}

	/// <summary>Drops the writes that were never made. Called once the connection has ended.</summary>
	private void DropPending()
	{
		while (true)
		{
			PendingWrite pending;

			lock (_pendingGate)
			{
				if (!_pending.TryDequeue(out pending))
				{
					return;
				}
			}

			pending.Abandon?.Invoke();
		}
	}

	private readonly record struct PendingWrite(Func<CancellationToken, ValueTask> Write, Action? Abandon);
}
