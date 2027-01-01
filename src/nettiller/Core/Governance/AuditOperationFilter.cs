// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// The filter that writes the <see cref="AuditEvent"/> of every operation of the client to the audit sinks, whatever way the operation ends: the event that records how it ended, and, when the audit fails closed or the operation is a
/// stream, the event that records that it started.
/// </summary>
/// <remarks>
/// <para>
/// <b>Position.</b> The client puts it behind its telemetry filter and in front of the filters that plugins registered, so the span of the operation is still current when a sink is called, and an operation that a filter of a
/// plugin refuses is audited too. A client builds it only when an audit sink is registered.
/// </para>
/// <para>
/// <b>The end event, in a <see langword="finally"/>.</b> The event that records how the operation ended is written after the rest of the pipeline has ended: on a result, on an exception of NetTiller (classified by <see cref="NetTillerFailureTable"/> through
/// <see cref="DeviceExceptionSanitizer"/>, never its message), on a refusal by another filter and on a cancellation. The result or the exception of the operation always reaches the caller unchanged.
/// </para>
/// <para>
/// <b>Denied.</b> A call that governance refused (an approval hook, a session write gate on the session of the call, or a command policy) is recorded as <see cref="AuditOutcome.Denied"/> with the reason code of the first refusal,
/// whatever the call came to afterwards: the filter reads the note that the refusal left on the <see cref="DeviceOperationContext"/>, not the exception that left the operation, because a step of the product can catch a refusal
/// and go on. A gate that has not answered within the time bound (<see cref="NetTillerOptions.GovernanceCallTimeout"/>) is a refusal of this kind, with the reason code of the bound; a connection guard that has not answered is a refusal by a
/// guard, which is audited as <see cref="AuditOutcome.Failed"/> with the failure kind of the refusal like every other
/// refusal by a guard, never as a denial. A request that a command policy refuses never enters the pipeline (it is
/// refused before the credentials are looked up), so the client writes its event through
/// <see cref="RecordDeniedAsync"/>. An operation that
/// the filter never sees for another reason (a request that is refused by the preflight, a credential that cannot be looked up) writes none.
/// </para>
/// <para>
/// <b>Fail closed.</b> When the domain fails closed (<see cref="AuditFailureMode.FailClosed"/>) the filter first writes an <see cref="AuditOutcome.Started"/> event, before anything behind it runs, so before an approval hook is asked
/// and before a lease is taken. When a sink cannot record it, the operation is not run: the caller gets a <see cref="NetTillerException"/> with fixed text (no device was touched, so <see cref="DeviceStateImpact.None"/>), and no
/// event follows. The event that records the end of an operation that did run stays best effort, as it is when the audit fails open.
/// </para>
/// <para>
/// <b>Streams.</b> A long-lived operation whose result is a stream is recorded at its start and at its end whatever the failure mode; the filter is around the whole life of the stream. When the audit fails open, a start that
/// cannot be recorded does not refuse the stream.
/// </para>
/// <para>
/// <b>Sinks.</b> Every sink is called, started in registration order and awaited together under one bound, <see cref="NetTillerOptions.SessionCloseTimeout"/> by the rule of the sessions. The token that a sink gets is
/// canceled at the bound, and it is not the token of the caller (an operation that the caller canceled is audited as well). A sink that throws, is canceled, or has not returned at the bound is logged once (event 11000, the type of
/// the exception, never its text) and its event is dropped; its late failure is read and dropped. A sink that answers at once costs no timer. Only the start event of a domain that fails closed depends on the answer of the sinks.
/// </para>
/// <para>
/// <b>Numbers.</b> Every event gets the next number of the counter that the container shares between the filters of its credential domains (<see cref="AuditEvent.Sequence"/>), taken when the event is created.
/// </para>
/// <para>
/// <b>A dry run.</b> A call that plans and does not write (<see cref="CommandOptions.DryRun"/>, <see cref="ConfigOptions.DryRun"/>) is audited as an operation of its kind: it ends normally, so the event is a
/// <see cref="AuditOutcome.Succeeded"/> event of the kind of the call, with the count of its commands, and the outcomes, the sequence and the sinks are those of any call. What tells a plan from a change is <see cref="AuditEvent.IsDryRun"/>, which the filter
/// copies from the context of the call to every event of it: the <see cref="AuditOutcome.Succeeded"/> event, a <see cref="AuditOutcome.Denied"/> or <see cref="AuditOutcome.Failed"/> event, the event that <see cref="RecordDeniedAsync"/> writes, and the
/// <see cref="AuditOutcome.Started"/> event of a domain that fails closed.
/// </para>
/// </remarks>
internal sealed partial class AuditOperationFilter : INetTillerOperationFilter
{
	/// <summary>The message of the refusal of an operation whose start could not be recorded; it names neither a sink nor what it threw.</summary>
	internal const string INTENT_REFUSED_MESSAGE = "The operation was refused because its start could not be recorded in the audit trail (the audit fails closed). Nothing was sent to the device.";

	private readonly IAuditSink[] _sinks;

	private readonly TimeProvider _timeProvider;

	private readonly TimeSpan _limit;

	private readonly ILogger _logger;

	private readonly IFailureClassifier? _classifier;

	private readonly AuditFailureMode _failureMode;

	private readonly AuditSequence _sequence;

	/// <summary>Initializes a new instance of the <see cref="AuditOperationFilter"/> class.</summary>
	/// <param name="sinks">The sinks, in registration order.</param>
	/// <param name="timeProvider">The clock of the timestamp, the duration and the bound.</param>
	/// <param name="limit">The close timeout of the sessions, which is the bound for the sinks.</param>
	/// <param name="logger">The logger that reports a sink that failed, or <see langword="null"/> for none.</param>
	/// <param name="classifier">The classifiers of failures of the container, which give the event the category of a failure that is not an exception of NetTiller, or <see langword="null"/> for none.</param>
	/// <param name="failureMode">What the filter does when a sink cannot record an event: <see cref="NetTillerOptions.AuditFailureMode"/> of the domain.</param>
	/// <param name="sequence">The counter that numbers the events, which the container shares between the filters of its credential domains, or <see langword="null"/> for a counter of this filter alone.</param>
	/// <exception cref="ArgumentNullException"><paramref name="sinks"/> or <paramref name="timeProvider"/> is <see langword="null"/>, or <paramref name="sinks"/> holds a <see langword="null"/> sink.</exception>
	internal AuditOperationFilter(IReadOnlyList<IAuditSink> sinks, TimeProvider timeProvider, TimeSpan limit, ILogger? logger = null, IFailureClassifier? classifier = null, AuditFailureMode failureMode = AuditFailureMode.FailOpen, AuditSequence? sequence = null)
	{
		ArgumentNullException.ThrowIfNull(sinks);
		ArgumentNullException.ThrowIfNull(timeProvider);

		_sinks = [.. sinks];
		foreach (IAuditSink sink in _sinks)
		{
			ArgumentNullException.ThrowIfNull(sink);
		}

		_timeProvider = timeProvider;
		_limit = SessionTranscriptRecorder.LimitOf(limit);
		_logger = logger ?? NullLogger.Instance;
		_classifier = classifier;
		_failureMode = failureMode;
		_sequence = sequence ?? new AuditSequence();
	}

	/// <inheritdoc/>
	/// <exception cref="NetTillerException">The audit fails closed and a sink could not record that the operation starts; the operation was not run.</exception>
	public async ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(continuation);

		DateTimeOffset started = _timeProvider.GetUtcNow();
		long begin = _timeProvider.GetTimestamp();
		AuditOutcome outcome = AuditOutcome.Failed;
		NetTillerFailureKind? failureKind = null;
		bool intentRefused = false;
		try
		{
			// A stream lasts, so its start is recorded whatever the failure mode; only a domain that fails closed depends on the answer.
			if ((_failureMode == AuditFailureMode.FailClosed || context.IsStream)
				&& !await WriteAsync(CreateEvent(context, started, AuditOutcome.Started, failureKind: null, reasonCode: null, TimeSpan.Zero)).ConfigureAwait(false)
				&& _failureMode == AuditFailureMode.FailClosed)
			{
				intentRefused = true;
				throw new NetTillerException(INTENT_REFUSED_MESSAGE) { FailureKind = NetTillerFailureKind.Unknown, DeviceStateImpact = DeviceStateImpact.None };
			}

			T result = await continuation(cancellationToken).ConfigureAwait(false);
			outcome = AuditOutcome.Succeeded;
			return result;
		}
		catch (Exception ex)
		{
			DeviceFailureDiagnostic diagnostic = DeviceExceptionSanitizer.Describe(ex, _classifier);
			failureKind = diagnostic.IsClassified ? diagnostic.FailureKind : null;
			throw;
		}
		finally
		{
			// An operation that was refused because its start could not be recorded has no end to record: the sinks are not asked again.
			if (!intentRefused)
			{
				// A refusal by governance is the outcome of the call whatever the call did with it: the note is read here, after the call, and not from the exception.
				string? reasonCode = context.DenialReasonCode;
				if (reasonCode is not null)
				{
					outcome = AuditOutcome.Denied;
					failureKind = null;
				}

				_ = await WriteAsync(CreateEvent(context, started, outcome, failureKind, reasonCode, _timeProvider.GetElapsedTime(begin))).ConfigureAwait(false);
			}
		}
	}

	/// <summary>Writes the event of a request that a command policy refused, which never enters the pipeline.</summary>
	/// <param name="context">The context of the call, on which the policy noted the reason code of its refusal.</param>
	/// <returns>A task that completes when every sink has answered or the bound has passed. It never throws: the refusal is not the sink's to change, whatever the mode of the audit is, and a failure of a sink is logged and its event dropped.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The event is the only one written for the request: the request is refused before anything is opened or asked, so there is no operation whose start a domain that fails closed would record. It has a duration of zero and the time at which
	/// the request was refused. A context that holds no refusal writes nothing.
	/// </remarks>
	internal async ValueTask RecordDeniedAsync(DeviceOperationContext context)
	{
		ArgumentNullException.ThrowIfNull(context);

		if (context.DenialReasonCode is not { } reasonCode)
		{
			return;
		}

		_ = await WriteAsync(CreateEvent(context, _timeProvider.GetUtcNow(), AuditOutcome.Denied, failureKind: null, reasonCode, TimeSpan.Zero)).ConfigureAwait(false);
	}

	// The one place that makes an event, and takes its number: the numbers are in the order in which the events are created.
	private AuditEvent CreateEvent(DeviceOperationContext context, DateTimeOffset started, AuditOutcome outcome, NetTillerFailureKind? failureKind, string? reasonCode, TimeSpan duration) =>
		new()
		{
			Timestamp = started,
			Kind = context.Kind,
			Host = context.Host,
			Port = context.Port,
			DeviceType = context.DeviceType,
			Identity = context.Identity,
			CredentialDomain = context.CredentialDomain,
			TransportName = context.TransportName,
			CommandCount = context.CommandCount,
			Outcome = outcome,
			FailureKind = failureKind,
			Duration = duration,
			Sequence = _sequence.Next(),
			Actor = context.Actor?.Id,
			ReasonCode = reasonCode,
			IsDryRun = context.IsDryRun,
			Protocol = context.Protocol,
			OperationName = context.OperationName,
			Access = context.Access is DeviceOperationAccess.Unspecified ? null : context.Access,
		};

	/// <summary>Logs that an audit sink failed and its event was dropped.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="exceptionType">The sanitized type name of the exception; its message is never logged.</param>
	[LoggerMessage(NetTillerLogEvents.Governance.AUDIT_SINK_FAILED, LogLevel.Warning, "An audit sink failed and its event was dropped. ExceptionType={ExceptionType}.", EventName = "AuditSinkFailed")]
	internal static partial void AuditSinkFailed(ILogger logger, string exceptionType);

	/// <summary>Reads the failure of a write that nobody waits for any more, so that it is not left unobserved.</summary>
	/// <param name="abandoned">The write.</param>
	private static void ObserveLaterFault(Task abandoned) =>
		_ = abandoned.ContinueWith(
			static task => _ = task.Exception,
			CancellationToken.None,
			TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
			TaskScheduler.Default);

	/// <summary>Cancels the token that the sinks got, when the bound has passed.</summary>
	/// <param name="state">The source of the token.</param>
	/// <remarks>
	/// The callback of a timer that is already running is not stopped when the filter disposes the timer, so it can reach the source after the writes have ended and the filter has disposed it. An exception that leaves the callback
	/// of a timer ends the process, so a source that is gone is not a failure here.
	/// </remarks>
	private static void CancelBound(object? state)
	{
		try
		{
			((CancellationTokenSource)state!).Cancel();
		}
		catch (ObjectDisposedException)
		{
			// The writes have ended and the source is gone; there is nobody left to cancel.
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever a sink throws is a failure of the sink, which never changes the result of the operation; its text is not passed on.")]
	private static Task StartWrite(IAuditSink sink, AuditEvent auditEvent, CancellationToken cancellationToken)
	{
		try
		{
			// A write that has completed successfully gives the cached completed task, so a sink that answers at once costs no allocation.
			return sink.WriteAsync(auditEvent, cancellationToken).AsTask();
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			return Task.FromException(ex);
		}
	}

	/// <summary>Writes the event to every sink. It never throws: the result of the operation is not the sink's to change.</summary>
	/// <param name="auditEvent">The event.</param>
	/// <returns>A task that completes when every sink has answered or the bound has passed, with <see langword="true"/> when every sink accepted the event and <see langword="false"/> when a sink threw, was canceled or did not answer within the bound (each is logged).</returns>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever a sink throws is a failure of the sink, which never changes the result of the operation; its text is not passed on.")]
	private async ValueTask<bool> WriteAsync(AuditEvent auditEvent)
	{
		using CancellationTokenSource bound = new();
		ITimer? timer = null;
		bool accepted = true;
		try
		{
			Task[] writes = new Task[_sinks.Length];
			for (int index = 0; index < writes.Length; index++)
			{
				writes[index] = StartWrite(_sinks[index], auditEvent, bound.Token);
			}

			foreach (Task write in writes)
			{
				if (!write.IsCompleted)
				{
					// The timer of the bound exists only once a sink has not answered at once.
					timer ??= _timeProvider.CreateTimer(CancelBound, bound, _limit, Timeout.InfiniteTimeSpan);
					try
					{
						await write.WaitAsync(bound.Token).ConfigureAwait(false);
					}
					catch (OperationCanceledException) when (!write.IsCompleted)
					{
						ObserveLaterFault(write);
						AuditSinkFailed(_logger, nameof(TimeoutException));
						accepted = false;
						continue;
					}
					catch (Exception ex) when (write.IsCompleted)
					{
						// The failure of the sink is read below.
						_ = ex;
					}
				}

				if (write.IsFaulted)
				{
					AuditSinkFailed(_logger, DeviceExceptionSanitizer.Describe(write.Exception!.InnerExceptions[0]).ExceptionType);
					accepted = false;
				}
				else if (write.IsCanceled)
				{
					AuditSinkFailed(_logger, nameof(OperationCanceledException));
					accepted = false;
				}
			}
		}
		finally
		{
			timer?.Dispose();
		}

		return accepted;
	}
}
