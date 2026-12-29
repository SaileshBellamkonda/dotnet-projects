// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Threading.Channels;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Audit.Syslog;

/// <summary>
/// An audit sink that exports events to a syslog collector.
/// </summary>
/// <remarks>
/// <para>
/// A write queues the message and returns; a task of its own sends them in order and tries again after a failure,
/// <see cref="SshSyslogOptions.ReconnectDelay"/> apart. The <c>sequenceId</c> counts the messages of this exporter from
/// 1. When <see cref="SshSyslogOptions.QueueCapacity"/> messages wait, further ones are dropped and counted, and after
/// the waiting ones are sent an event of type <see cref="SshAuditEventTypes.EVENTS_LOST"/> with the property
/// <c>count</c> says how many. That event is not part of a chain.
/// </para>
/// <para>
/// A failed send is logged as event 17602 with the type of the error, once until a send succeeds again. Over UDP only a
/// failure on this machine shows, such as a name that cannot be resolved: nothing tells whether a collector is there.
/// </para>
/// <para>
/// Disposing sends what waits as far as the transport takes it at once, for two seconds at most, and then disposes the
/// transport. What was not sent is gone and counted as dropped, and an exporter that stops with dropped events logs
/// their number as event 17604.
/// </para>
/// <para>
/// Specification: RFC 5424 section 7.3.1.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class SshSyslogExporter : ISshAuditSink, IAsyncDisposable
{
	/// <summary>The key of the sink <see cref="SshSyslogBuilderExtensions.AddSyslogExport"/> adds.</summary>
	public const string SINK_NAME = "syslog";

	private static readonly TimeSpan Drain = TimeSpan.FromSeconds(2);

	private readonly Lock _gate = new();
	private readonly Channel<Waiting> _queue = Channel.CreateUnbounded<Waiting>(new UnboundedChannelOptions { SingleReader = true });
	private readonly CancellationTokenSource _closing = new();
	private readonly CancellationTokenSource _abort = new();
	private readonly SshSyslogMessageWriter _writer;
	private readonly ISshSyslogTransport _transport;
	private readonly TimeProvider _time;
	private readonly TimeSpan _delay;
	private readonly int _capacity;
	private readonly ILogger? _logger;
	private readonly Task _sending;
	private int _sequenceId;
	private int _pending;
	private long _dropped;
	private Waiting? _report;
	private Task? _disposal;

	// Only the sending task reads and writes it.
	private bool _unreachable;

	/// <summary>Initializes a new instance of the <see cref="SshSyslogExporter"/> class with a built-in transport.</summary>
	/// <param name="options">The settings.</param>
	/// <param name="loggerFactory">What logs a collector that cannot be reached, or <see langword="null"/> for none.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the settings cannot be used.</exception>
	public SshSyslogExporter(SshSyslogOptions options, ILoggerFactory? loggerFactory = null)
		: this(options, BuiltIn(options), loggerFactory)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SshSyslogExporter"/> class with a transport.</summary>
	/// <param name="options">The settings.</param>
	/// <param name="transport">The transport, which the exporter disposes.</param>
	/// <param name="loggerFactory">What logs a collector that cannot be reached, or <see langword="null"/> for none.</param>
	/// <exception cref="ArgumentNullException">
	/// Thrown when <paramref name="options"/> or <paramref name="transport"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">Thrown when the settings cannot be used.</exception>
	public SshSyslogExporter(SshSyslogOptions options, ISshSyslogTransport transport, ILoggerFactory? loggerFactory = null)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(transport);
		SshSyslogSettings.ThrowIfAny(SshSyslogSettings.OfQueue(options), nameof(options));

		_writer = new SshSyslogMessageWriter(options);
		_transport = transport;
		_time = options.TimeProvider;
		_delay = options.ReconnectDelay;
		_capacity = options.QueueCapacity;
		_logger = loggerFactory?.CreateLogger("GoldBull.Ssh.Audit");
		_sending = Task.Run(SendAllAsync);
	}

	/// <summary>Gets how many events were dropped: the queue was full, or the exporter stopped before it sent them.</summary>
	/// <value>It only rises.</value>
	public long DroppedMessages
	{
		get
		{
			lock (_gate)
			{
				return _dropped;
			}
		}
	}

	/// <inheritdoc/>
	/// <remarks>It waits for nothing: the collector is reached afterwards.</remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="auditEvent"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">Thrown when the queue is full; the event is counted as dropped.</exception>
	/// <exception cref="ObjectDisposedException">Thrown when the exporter is disposed.</exception>
	public ValueTask WriteAsync(SshAuditEvent auditEvent, SshAuditChainLink? chain = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(auditEvent);

		if (cancellationToken.IsCancellationRequested)
		{
			return ValueTask.FromCanceled(cancellationToken);
		}

		lock (_gate)
		{
			if (_disposal is not null)
			{
				return ValueTask.FromException(new ObjectDisposedException(nameof(SshSyslogExporter)));
			}

			if (_pending >= _capacity)
			{
				_dropped++;

				if (_report is null)
				{
					// Its place is behind what waits now, and ahead of what is queued once there is room again.
					_report = new Waiting(_sequenceId = Following(_sequenceId), Message: null);
					_ = _queue.Writer.TryWrite(_report);
				}

				_report.Lost++;

				return ValueTask.FromException(new InvalidOperationException("The syslog queue is full; the event is dropped."));
			}

			int number = Following(_sequenceId);
			byte[] message = _writer.Write(auditEvent, chain, number);
			_sequenceId = number;
			_pending++;
			_ = _queue.Writer.TryWrite(new Waiting(number, message));
		}

		return ValueTask.CompletedTask;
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

	// From 1 to 2147483647, and then from 1 again (RFC 5424 section 7.3.1).
	private static int Following(int number) => number == int.MaxValue ? 1 : number + 1;

	private static ISshSyslogTransport BuiltIn(SshSyslogOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		// Checked first, so that a transport is not made for an exporter that is refused.
		SshSyslogSettings.ThrowIfAny(SshSyslogSettings.OfQueue(options), nameof(options));
		SshSyslogSettings.ThrowIfAny(SshSyslogSettings.OfMessage(options), nameof(options));

		return options.Transport switch
		{
			SshSyslogTransportKind.Udp => new SshSyslogUdpTransport(options),
			SshSyslogTransportKind.Tls => new SshSyslogTlsTransport(options),
			_ => throw new ArgumentException($"{nameof(SshSyslogOptions.Transport)} is unknown.", nameof(options)),
		};
	}

	private async Task SendAllAsync()
	{
		await foreach (Waiting next in _queue.Reader.ReadAllAsync(_abort.Token).ConfigureAwait(false))
		{
			byte[] message = next.Message ?? Report(next);

			while (!await TrySendAsync(message).ConfigureAwait(false))
			{
				// While the exporter stops, a message gets one more attempt and no pause.
				if (_closing.IsCancellationRequested)
				{
					return;
				}

				await Task.Delay(_delay, _time, _closing.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			}

			if (next.Message is not null)
			{
				lock (_gate)
				{
					_pending--;
				}
			}
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A transport is a plug-in; whatever it throws is tried again.")]
	private async Task<bool> TrySendAsync(byte[] message)
	{
		try
		{
			await _transport.SendAsync(message, _abort.Token).ConfigureAwait(false);
			_unreachable = false;

			return true;
		}
		catch (Exception exception) when (!_abort.IsCancellationRequested)
		{
			// Once for an outage, not once for every attempt.
			if (!_unreachable)
			{
				_unreachable = true;
				SshSyslogLog.CollectorUnreachable(_logger, exception.GetType().Name);
			}

			return false;
		}
	}

	private byte[] Report(Waiting report)
	{
		long lost;

		lock (_gate)
		{
			// What is dropped from here on is reported by the next one.
			lost = report.Lost;
			_report = null;
		}

		return _writer.Write(
			new SshAuditEvent
			{
				Type = SshAuditEventTypes.EVENTS_LOST,
				Time = _time.GetUtcNow(),
				Outcome = SshAuditOutcome.Failure,
				Properties = new Dictionary<string, string>(StringComparer.Ordinal) { ["count"] = lost.ToString(CultureInfo.InvariantCulture) },
			},
			chain: null,
			report.SequenceId);
	}

	private async Task StopAsync()
	{
		// Out of the gate, which the caller holds.
		await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
		await _closing.CancelAsync().ConfigureAwait(false);
		_ = _queue.Writer.TryComplete();
		await _sending.WaitAsync(Drain).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		await _abort.CancelAsync().ConfigureAwait(false);

		// A transport that does not heed the cancellation is left.
		await _sending.WaitAsync(Drain).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		long dropped;

		lock (_gate)
		{
			_dropped += _pending;
			dropped = _dropped;
		}

		if (dropped > 0)
		{
			SshSyslogLog.StoppedWithLoss(_logger, dropped);
		}

		await DisposeTransportAsync().WaitAsync(Drain).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

		if (_sending.IsCompleted)
		{
			_closing.Dispose();
			_abort.Dispose();
		}
	}

	// An async method, so that what the transport throws at once is in the task as well.
	private async Task DisposeTransportAsync() => await _transport.DisposeAsync().ConfigureAwait(false);

	// A message in the queue, or the place of the report of what was dropped, which has none yet.
	private sealed record Waiting(int SequenceId, byte[]? Message)
	{
		/// <summary>Gets or sets how many events the report says were dropped; guarded by the gate.</summary>
		public long Lost { get; set; }
	}
}
