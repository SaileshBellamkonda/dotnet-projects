// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.AuditChain;

/// <summary>
/// The audit sink that writes the hash-chained audit: it makes one record of each event, chained to the record before it, and appends it to the destination of the host as one line, flushed, before it returns.
/// </summary>
/// <remarks>
/// <para>
/// <b>One chain.</b> The sink is a singleton, shared by every credential domain and every caller, and its calls are serialized: one record is made and written at a time, so the index of a record is the count of the records before it and the hash it names is the hash of the record
/// that was written before it, however many operations write at once. The chain numbers its own records; <see cref="AuditEvent.Sequence"/> is hashed as a member of the event and is never the index (it has gaps, and it arrives out of order). The sink never reads the clock.
/// </para>
/// <para>
/// <b>Appended before it returns.</b> A call that returns without throwing has written its record to the destination and flushed it, except that an event that is not the start of an operation and is dropped completes without throwing and is counted (see below): acceptance is the append, not a place in a queue, so the event of a start of a domain that fails closed is on its way to storage before the operation runs. What
/// Flush does is the stream's matter (a file stream's flush reaches the operating system, not necessarily the disk). A call that is still waiting when the process ends is lost, and so is a record that was being written. The contract of a sink says that a sink queues or drops
/// instead of making an operation wait; this sink does neither for a record that fits: it waits for the records ahead of it, and no more than <c>MaxPendingRecords</c> calls wait at once, so a slow destination holds up at most that many callers, each for no longer than the bound
/// that the core puts on a sink (the call returns its task before it does any input or output, so the bound counts from the start).
/// </para>
/// <para>
/// <b>What a call does when it cannot write.</b> The sink looks at the outcome of an event, never at the failure mode of the domain, which belongs to the core: only a domain that fails closed writes the event of a start (<see cref="AuditOutcome.Started"/>). The core refuses
/// the operation when the call for its start throws, and when the call for any other event throws it logs the failure once, as the event 11000, and goes on. The sink throws, for every event, when the destination cannot be opened, when it cannot be measured or moved to its end, when a destination that holds data is refused
/// because the chain starts at the genesis, when a write or a flush fails, when the chain stopped after such a failure and when the wait for the chain was canceled, so that the failure of a destination is never quiet. It is quiet, and drops any event but the start of an
/// operation (which throws), in three cases that are not failures of the destination: the pending records are at the limit (back-pressure, which a host sees in <see cref="IAuditChainStatus"/>), the sink was disposed, and the record cannot be made (a text that is not valid
/// Unicode, a record over the limit). Every event that was not written is counted (<see cref="DroppedRecords"/>). A write or a flush that fails stops the chain: the destination may hold half a record, so nothing more is written (<see cref="IsFaulted"/>) until the container starts
/// again, and a domain that fails closed refuses every operation until then. A record that cannot be made is refused before anything is written and does not stop the chain. The token of the caller only ends the wait for the chain; it never reaches the destination, so a
/// cancellation never leaves half a line. All the operations of the container share the one chain and its one gate, so a write that hangs holds up every operation whose event waits behind it, each for up to the bound that the core puts on a sink, and a domain that fails open
/// pays that for the end event of each operation.
/// </para>
/// <para>
/// <b>Where it writes.</b> The sink appends at the end of a destination that can be sought, whatever the position of the stream: it moves the stream to its end when it opens it, so a stream that the host opened without append, which stands at its start, is not written over the
/// records that are in it, and a stream that was opened for append is not harmed. A destination that cannot be sought is written at its current position. A stream that cannot be measured or moved is an open that failed, and every stream that fails to open is disposed.
/// </para>
/// <para>
/// <b>What the file cannot say.</b> A start with no end record does not mean that the operation did not run: the end event of an operation that ran can be dropped (the chain was full, the destination failed, the wait was canceled, the sink was disposed) and the file holds
/// no trace of it, because a record is numbered when it is appended. Only <see cref="DroppedRecords"/>, which is in memory and lost when the process ends, counts such an event. The bound that the core puts on a sink ends the wait of the operation, not the work of the sink: a
/// record whose append has begun is finished after the bound, so the chain can hold the start of an operation that was refused because its start was not recorded in time. Four texts of an event come from the call and from the device (the host, the identity, the device type
/// and the credential domain): one that is not valid Unicode, an unpaired surrogate, cannot be hashed, so every event of that device is dropped and counted until the text is changed, and in a domain that fails closed every operation on it is refused. The actor is checked by
/// the core.
/// </para>
/// <para>
/// <b>Disposal.</b> Disposing the sink waits for the record that is being written for at most five seconds, counted by the time provider of the container for the asynchronous disposal and in real time for the synchronous one, which blocks its thread and so cannot rely on a clock that may not tick (a provisional bound that the package fixes). When the bound passes, the disposal returns and
/// leaves the destination alone: a write may still be using the stream, so the stream is neither flushed nor disposed, it is released when the garbage collector finalizes it, and <see cref="IAuditChainStatus.AbandonedStreams"/> counts it. The calls that wait behind the record
/// when the sink is disposed are not written: each finds the sink disposed, is counted as dropped, and a call for the start of an operation throws an <see cref="ObjectDisposedException"/>. Only the first disposal does anything, in either way:
/// a container that disposes the one instance through the three services that it is registered as waits once, not three times.
/// </para>
/// <para>
/// <b>Writers and keys.</b> A destination has one writer, one sink. A second process or container that appends to the same destination forks the chain: each numbers its records from the head it knows, and the verifier stops at the first record that does not fit. The format
/// text is inside the hash and not in the line, so a line does not say which format it is. The hash is not keyed and the head of the chain is not kept anywhere else (see <see cref="AuditChainVerifier"/> and <see cref="IAuditChainStatus"/>).
/// </para>
/// </remarks>
internal sealed class HashChainedAuditSink : IAuditSink, IAuditChainStatus, IDisposable, IAsyncDisposable
{
	/// <summary>The most that a disposal waits for the record that is being written, in seconds. Provisional: the package fixes it and a host cannot change it.</summary>
	internal const int DISPOSAL_BOUND_SECONDS = 5;

	private static readonly TimeSpan _disposalBound = TimeSpan.FromSeconds(DISPOSAL_BOUND_SECONDS);

	private readonly Func<Stream> _destination;

	private readonly int _maxPendingRecords;

	private readonly TimeProvider _timeProvider;

	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed",
		Justification = "The gate holds nothing to release (nobody reads its wait handle), and disposing it would strand the callers that wait for it: after the disposal each of them takes the gate in turn and finds the sink disposed.")]
	private readonly SemaphoreSlim _gate = new(1, 1);

	private Stream? _stream;

	private AuditChainHead _head;

	private long _dropped;

	private long _abandoned;

	private int _pending;

	private bool _faulted;

	private int _disposed;

	/// <summary>Initializes a new instance of the <see cref="HashChainedAuditSink"/> class.</summary>
	/// <param name="destination">Opens the destination: a stream that can be written, which the sink owns from then on. It is called at the first write, and again at the next write when it fails.</param>
	/// <param name="continueFrom">The head of the chain that the destination already holds, or <see cref="AuditChainHead.Genesis"/> for a chain that starts now.</param>
	/// <param name="maxPendingRecords">The most calls that may wait for the chain or be written at once, at least one.</param>
	/// <param name="timeProvider">The time provider that counts the bound of the disposal, or <see langword="null"/> for the system one.</param>
	/// <exception cref="ArgumentNullException"><paramref name="destination"/> or <paramref name="continueFrom"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="maxPendingRecords"/> is less than one.</exception>
	internal HashChainedAuditSink(Func<Stream> destination, AuditChainHead continueFrom, int maxPendingRecords, TimeProvider? timeProvider = null)
	{
		ArgumentNullException.ThrowIfNull(destination);
		ArgumentNullException.ThrowIfNull(continueFrom);
		ArgumentOutOfRangeException.ThrowIfLessThan(maxPendingRecords, 1);

		_destination = destination;
		_head = continueFrom;
		_maxPendingRecords = maxPendingRecords;
		_timeProvider = timeProvider ?? TimeProvider.System;
	}

	/// <inheritdoc/>
	public AuditChainHead Head => Volatile.Read(ref _head);

	/// <inheritdoc/>
	public long DroppedRecords => Interlocked.Read(ref _dropped);

	/// <inheritdoc/>
	public int PendingRecords => Volatile.Read(ref _pending);

	/// <inheritdoc/>
	public bool IsFaulted => Volatile.Read(ref _faulted);

	/// <inheritdoc/>
	public long AbandonedStreams => Interlocked.Read(ref _abandoned);

	/// <summary>Writes the audit event of one operation to the chain.</summary>
	/// <param name="auditEvent">The event.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete. It ends the wait for the chain and never reaches the destination.</param>
	/// <returns>A task that completes when the record was written and flushed, or when the event was dropped quietly (see the remarks of the class).</returns>
	/// <exception cref="ArgumentNullException"><paramref name="auditEvent"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The destination cannot be opened or was refused, the chain stopped after a failure of the destination, or, for the event of a start, the pending records are at the limit or the record cannot be made.</exception>
	/// <exception cref="OperationCanceledException">The token was canceled while the call waited for the chain (whatever the event).</exception>
	/// <exception cref="ObjectDisposedException">The event is the start of an operation and the sink was disposed.</exception>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter. The task is returned before any input or output is done, and a failure of the destination (the exception that it throws) fails the task for every event.</para>
	/// </remarks>
	public ValueTask WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(auditEvent);

		return new ValueTask(AppendAsync(auditEvent, cancellationToken));
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		if (Interlocked.Exchange(ref _disposed, 1) != 0)
		{
			return;
		}

		// The calling thread blocks here, so the bound is counted in real time: a clock that does not tick (a manual clock, a provider whose timers never fire) would otherwise block it for ever behind a stuck write.
		using CancellationTokenSource bound = new(_disposalBound, TimeProvider.System);
		try
		{
			_gate.Wait(bound.Token);
		}
		catch (OperationCanceledException)
		{
			// A write or an open that has not finished is not waited for any longer, and its stream is not disposed under it.
			_ = Interlocked.Increment(ref _abandoned);
			return;
		}

		try
		{
			_stream?.Dispose();
			_stream = null;
		}
		finally
		{
			_ = _gate.Release();
		}
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _disposed, 1) != 0)
		{
			return;
		}

		using CancellationTokenSource bound = new(_disposalBound, _timeProvider);
		try
		{
			await _gate.WaitAsync(bound.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			// A write or an open that has not finished is not waited for any longer, and its stream is not disposed under it.
			_ = Interlocked.Increment(ref _abandoned);
			return;
		}

		try
		{
			if (_stream is not null)
			{
				await _stream.DisposeAsync().ConfigureAwait(false);
				_stream = null;
			}
		}
		finally
		{
			_ = _gate.Release();
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever stops a record from being written is counted and passed on to the core, which decides what it means for the operation.")]
	private async Task AppendAsync(AuditEvent auditEvent, CancellationToken cancellationToken)
	{
		// The bound that the core puts on a sink counts from the moment the sink has returned its task, so no input or output may run on the thread of the caller.
		await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
		try
		{
			await AppendWithinLimitAsync(auditEvent, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = Interlocked.Increment(ref _dropped);
			throw;
		}
	}

	private async Task AppendWithinLimitAsync(AuditEvent auditEvent, CancellationToken cancellationToken)
	{
		if (Interlocked.Increment(ref _pending) > _maxPendingRecords)
		{
			_ = Interlocked.Decrement(ref _pending);
			DropUnlessStarted(auditEvent, new InvalidOperationException("The audit chain is full: its pending records are at the limit."));
			return;
		}

		try
		{
			await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
			try
			{
				await AppendHoldingTheGateAsync(auditEvent).ConfigureAwait(false);
			}
			finally
			{
				_ = _gate.Release();
			}
		}
		finally
		{
			_ = Interlocked.Decrement(ref _pending);
		}
	}

	private async Task AppendHoldingTheGateAsync(AuditEvent auditEvent)
	{
		if (Volatile.Read(ref _disposed) != 0)
		{
			DropUnlessStarted(auditEvent, new ObjectDisposedException(nameof(HashChainedAuditSink)));
			return;
		}

		if (Volatile.Read(ref _faulted))
		{
			throw new InvalidOperationException("The audit chain stopped after a write failed; nothing more is written until the container is started again.");
		}

		Stream stream = _stream ??= OpenDestination();
		AuditChainHead head = _head;
		ChainRecord record;
		try
		{
			record = ChainRecord.Create(head.Count, head.Hash, auditEvent);
		}
		catch (Exception ex) when (ex is InvalidOperationException or EncoderFallbackException)
		{
			// A record that cannot be made is refused here, before anything is written: that is no failure of the destination.
			DropUnlessStarted(auditEvent, ex);
			return;
		}

		try
		{
			// The token of the caller never reaches the destination: a canceled write could leave half a line.
			await stream.WriteAsync(record.ToLine(), CancellationToken.None).ConfigureAwait(false);
			await stream.FlushAsync(CancellationToken.None).ConfigureAwait(false);
		}
		catch
		{
			Volatile.Write(ref _faulted, true);
			throw;
		}

		Volatile.Write(ref _head, new AuditChainHead(head.Count + 1, record.Hash));
	}

	// A refusal that is not a failure of the destination: the event of a start fails, which the call counts as it passes the failure on, and any other event is dropped and counted here.
	private void DropUnlessStarted(AuditEvent auditEvent, Exception reason)
	{
		if (auditEvent.Outcome == AuditOutcome.Started)
		{
			throw reason;
		}

		_ = Interlocked.Increment(ref _dropped);
	}

	private Stream OpenDestination()
	{
		Stream stream = _destination() ?? throw new InvalidOperationException("The destination of the audit chain was not opened.");
		try
		{
			Prepare(stream);
		}
		catch
		{
			// Whatever stops the destination from being used, the stream that was opened is let go of, so that a retry does not leak one.
			stream.Dispose();
			throw;
		}

		return stream;
	}

	private void Prepare(Stream stream)
	{
		if (!stream.CanWrite)
		{
			throw new InvalidOperationException("The destination of the audit chain cannot be written.");
		}

		// A destination that cannot be sought is written at its current position and cannot be checked.
		if (!stream.CanSeek)
		{
			return;
		}

		bool holdsData;
		try
		{
			holdsData = stream.Length > 0;

			// Records are appended at the end whatever the position of a stream that the host opened without append, so that no record is written over one that is there.
			_ = stream.Seek(0, SeekOrigin.End);
		}
		catch (Exception)
		{
			// The text is fixed: what such a failure says can hold a path.
			throw new InvalidOperationException("The destination of the audit chain cannot be measured or positioned at its end.");
		}

		// A chain that starts at the genesis in a destination that holds data would put a second genesis into it, and the verifier stops at the join, so what follows is never checked: refuse it.
		if (_head.Count == 0 && holdsData)
		{
			throw new InvalidOperationException("The destination of the audit chain already holds data, and the chain starts at the genesis: continue the chain from its head, or use an empty destination.");
		}
	}
}
