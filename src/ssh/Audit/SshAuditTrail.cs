// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Globalization;
using System.Threading.Channels;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Audit;

/// <summary>
/// Chains audit events and hands them to every sink through a queue of its own.
/// </summary>
/// <remarks>
/// <para>
/// With <see cref="SshAuditBuilderExtensions.AddAuditTrail"/> the events of a client or a server go through the trail of
/// its container to the sinks registered there. Every sink gets the same events in the same order, at its own pace: a
/// slow one delays neither the others nor the connection.
/// </para>
/// <para>
/// The events form one chain, as <see cref="SshAuditChain"/> describes, and every sink is handed each event with its
/// link. An event a sink does not take is a gap in what that sink holds, which a check of its chain reports. A trail
/// starts a new chain unless <see cref="SshAuditOptions.ResumeFrom"/> names the one to go on from.
/// </para>
/// <para>
/// An event a sink cannot take, because it failed or is <see cref="SshAuditOptions.QueueCapacity"/> events behind, is
/// lost for that sink and counted. Once a sink that lost events takes them again and is no more than half that far
/// behind, every sink is given an event of type <see cref="SshAuditEventTypes.EVENTS_LOST"/>, whose property
/// <c>count</c> says how many that sink lost and whose property <c>sink</c> names its type.
/// </para>
/// <para>
/// A failure is known only once a sink has been called, so what <see cref="SshAuditFailurePolicy.Refuse"/> refuses is
/// what comes after it. Disposing gives the sinks two seconds to take what is queued, then cancels the writes; events
/// not taken by then are lost. A trail that stops with events lost, then or earlier, logs their number as event 17603.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshAuditTrail : ISshAuditRecorder, IAsyncDisposable
{
	// Who logged in and what an administrator did are what a trail is kept for.
	internal static readonly ImmutableArray<string> AlwaysRecorded = [SshAuditEventTypes.ADMINISTRATION, SshAuditEventTypes.AUTHENTICATION];

	private static readonly TimeSpan Drain = TimeSpan.FromSeconds(2);

	private readonly Lock _gate = new();
	private readonly CancellationTokenSource _stop = new();
	private readonly ImmutableArray<SinkQueue> _queues;
	private readonly FrozenSet<string> _excluded;
	private readonly int _capacity;
	// Gap OPS-G9.
	private readonly SshAuditFailurePolicy _policy;
	private readonly TimeProvider _time;
	private readonly ILogger? _logger;
	private readonly SshAuditChain _chain;
	private long _lost;
	private Task? _disposal;

	/// <summary>Initializes a new instance of the <see cref="SshAuditTrail"/> class.</summary>
	/// <param name="options">The settings.</param>
	/// <param name="sinks">The sinks, which the trail does not dispose.</param>
	/// <param name="loggerFactory">What logs a sink that fails or falls behind, or <see langword="null"/> for none.</param>
	/// <param name="timeProvider">The clock of the events the trail raises itself; the system clock by default.</param>
	/// <exception cref="ArgumentNullException">Thrown when the settings or the sinks are <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// Thrown when the settings leave out a kind of event that is always recorded, or give a queue that holds nothing, an
	/// unknown policy or a head that no chain has.
	/// </exception>
	public SshAuditTrail(
		SshAuditOptions options,
		IEnumerable<ISshAuditSink> sinks,
		ILoggerFactory? loggerFactory = null,
		TimeProvider? timeProvider = null)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(sinks);
		ArgumentOutOfRangeException.ThrowIfLessThan(options.QueueCapacity, 1, nameof(options));

		if (!Enum.IsDefined(options.FailurePolicy))
		{
			throw new ArgumentException("The failure policy is unknown.", nameof(options));
		}

		if (AlwaysRecorded.FirstOrDefault(options.ExcludedEventTypes.Contains) is string type)
		{
			throw new ArgumentException($"The event type '{type}' is always recorded.", nameof(options));
		}

		_chain = new SshAuditChain(options.ResumeFrom);
		_capacity = options.QueueCapacity;
		_policy = options.FailurePolicy;
		_excluded = options.ExcludedEventTypes.ToFrozenSet(StringComparer.Ordinal);
		_time = timeProvider ?? TimeProvider.System;
		_logger = loggerFactory?.CreateLogger("GoldBull.Ssh.Audit");
		_queues = [.. sinks.Select(static sink => new SinkQueue(sink))];

		foreach (SinkQueue queue in _queues)
		{
			queue.Writing = Task.Run(() => WriteAllAsync(queue));
		}
	}

	/// <summary>Gets how many events sinks did not get, over all of them.</summary>
	/// <value>It only rises.</value>
	public long LostEvents
	{
		get
		{
			lock (_gate)
			{
				return _lost;
			}
		}
	}

	/// <summary>Gets how far the slowest sink is behind.</summary>
	/// <value>The events it was handed and has not yet taken.</value>
	public int PendingEvents
	{
		get
		{
			lock (_gate)
			{
				return _queues.Length == 0 ? 0 : _queues.Max(static queue => queue.Pending);
			}
		}
	}

	/// <summary>Gets the newest point of the chain, which a host keeps to check the chain and to go on from it.</summary>
	/// <value>
	/// <see langword="null"/> before the first event of a new chain. It is that of the newest event recorded, which sinks
	/// that are behind do not hold yet.
	/// </value>
	public SshAuditChainHead? Head => _chain.Head;

	/// <summary>Records an event, of the libraries, a plug-in or the application.</summary>
	/// <remarks>It waits for no sink.</remarks>
	/// <param name="auditEvent">The event. The trail gives it its sequence number.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns <see langword="false"/> when the operation the event belongs to is
	/// to be refused, because a sink cannot take it and the policy is <see cref="SshAuditFailurePolicy.Refuse"/>. A sink
	/// that can take it still gets the event.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="auditEvent"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when a property or a text the event needs has no value.</exception>
	public ValueTask<bool> RecordAsync(SshAuditEvent auditEvent, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(auditEvent);

		if (_excluded.Contains(auditEvent.Type))
		{
			return ValueTask.FromResult(true);
		}

		// Out of the gate: the properties are a collection of the caller.
		SshAuditEvent snapshot = SshAuditEncoding.Snapshot(auditEvent);
		bool taken;
		bool fellBehind;

		lock (_gate)
		{
			taken = Take(snapshot, out fellBehind);
		}

		if (fellBehind)
		{
			SshAuditTrailLog.SinkBehind(_logger, _capacity);
		}

		return ValueTask.FromResult(taken);
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync()
	{
		lock (_gate)
		{
			_disposal ??= StopAsync();

			return new ValueTask(_disposal);
		}
	}

	// Chains an event and queues it for every sink that has room. The caller holds the gate.
	private bool Take(SshAuditEvent auditEvent, out bool fellBehind)
	{
		fellBehind = false;

		if (_disposal is not null)
		{
			_lost += _queues.Length;

			return _policy == SshAuditFailurePolicy.Continue;
		}

		SshAuditRecord record = _chain.AppendSnapshot(auditEvent);
		bool taken = true;

		foreach (SinkQueue queue in _queues)
		{
			if (queue.Pending >= _capacity)
			{
				fellBehind |= queue.Unreported == 0;
				queue.Unreported++;
				_lost++;
				taken = false;

				continue;
			}

			queue.Pending++;
			_ = queue.Events.Writer.TryWrite(record);
			taken &= !queue.Failing;
		}

		return taken || _policy == SshAuditFailurePolicy.Continue;
	}

	// One sink, one event at a time, in the order of the numbers.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A sink is a plug-in; its failure is a loss that is counted.")]
	private async Task WriteAllAsync(SinkQueue queue)
	{
		await foreach (SshAuditRecord record in queue.Events.Reader.ReadAllAsync(_stop.Token).ConfigureAwait(false))
		{
			Exception? failure = null;

			try
			{
				await queue.Sink.WriteAsync(record.Event, record.Chain, _stop.Token).ConfigureAwait(false);
			}
			catch (Exception exception) when (!_stop.IsCancellationRequested)
			{
				failure = exception;
			}

			bool failed;

			lock (_gate)
			{
				failed = failure is not null && !queue.Failing;
				Settle(queue, record.Event.Sequence, failure is null);
			}

			if (failed)
			{
				SshAuditTrailLog.SinkFailed(_logger, queue.Sink.GetType().Name, failure!.GetType().Name);
			}
		}
	}

	// What one write came to. The caller holds the gate.
	private void Settle(SinkQueue queue, long number, bool written)
	{
		queue.Pending--;
		queue.Failing = !written;

		if (!written)
		{
			// A report that was not taken is owed still.
			queue.Unreported += number == queue.Report.Number ? queue.Report.Count : 1;
			_lost++;

			return;
		}

		if (queue.Unreported == 0 || queue.Pending > _capacity / 2 || _excluded.Contains(SshAuditEventTypes.EVENTS_LOST) || _disposal is not null)
		{
			return;
		}

		long count = queue.Unreported;
		queue.Unreported = 0;
		queue.Report = (_chain.NextSequence, count);
		_ = Take(
			new SshAuditEvent
			{
				Type = SshAuditEventTypes.EVENTS_LOST,
				Time = _time.GetUtcNow(),
				Outcome = SshAuditOutcome.Failure,
				Properties = new Dictionary<string, string>(StringComparer.Ordinal)
				{
					["count"] = count.ToString(CultureInfo.InvariantCulture),
					["sink"] = queue.Sink.GetType().Name,
				},
			},
			out _);
	}

	private async Task StopAsync()
	{
		// Out of the gate, which the caller holds.
		await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);

		foreach (SinkQueue queue in _queues)
		{
			_ = queue.Events.Writer.TryComplete();
		}

		Task written = Task.WhenAll(_queues.Select(static queue => queue.Writing));
		await written.WaitAsync(Drain).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		await _stop.CancelAsync().ConfigureAwait(false);

		// A sink that does not heed the cancellation is left.
		await written.WaitAsync(Drain).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

		long lost;

		lock (_gate)
		{
			_lost += _queues.Sum(static queue => queue.Pending);
			lost = _lost;
		}

		if (lost > 0)
		{
			SshAuditTrailLog.StoppedWithLoss(_logger, lost);
		}

		if (written.IsCompleted)
		{
			_stop.Dispose();
		}
	}

	// The events of one sink; all but the sink and the queue itself is guarded by the gate.
	private sealed class SinkQueue(ISshAuditSink sink)
	{
		public ISshAuditSink Sink => sink;

		public Channel<SshAuditRecord> Events { get; } = Channel.CreateUnbounded<SshAuditRecord>(new UnboundedChannelOptions { SingleReader = true });

		public Task Writing { get; set; } = Task.CompletedTask;

		public int Pending { get; set; }

		/// <summary>Gets or sets how many events the sink has lost that no report says.</summary>
		public long Unreported { get; set; }

		/// <summary>Gets or sets the number and the count of the newest report about this sink.</summary>
		public (long Number, long Count) Report { get; set; }

		/// <summary>Gets or sets whether the last write failed.</summary>
		public bool Failing { get; set; }
	}
}
