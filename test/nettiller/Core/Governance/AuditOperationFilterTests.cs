// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of <see cref="AuditOperationFilter"/>: one event for each operation of every kind, whether it succeeds, fails, is refused or is cancelled, with the classification of the failure and never its text; the result and the
/// exception of the operation are never changed by a sink that throws, is cancelled or hangs; and every sink is called, in registration order.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AuditOperationFilterTests
{
	private const string LATE_SINK_FAULT = "audit-filter-test: the abandoned sink failed too late";

	private static readonly TimeSpan _limit = TimeSpan.FromSeconds(10);

	private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 10, 31, 12, 0, 0, TimeSpan.Zero));

	private readonly EventLogger _logger = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>Gets one row for each kind of operation.</summary>
	/// <value>The kinds.</value>
	public static TheoryData<DeviceOperationKind> Kinds => [.. Enum.GetValues<DeviceOperationKind>()];

	private static DeviceOperationContext ContextOf(DeviceOperationKind kind = DeviceOperationKind.SendCommand, bool dryRun = false) =>
		new(kind, "device.example.com", 2200, "linux", "cmdb-9", deviceKey: "cmdb-9", credentialDomain: "lab", transportName: "ssh", commandCount: 3) { IsDryRun = dryRun };

	private AuditOperationFilter Filter(params IReadOnlyList<IAuditSink> sinks) => new(sinks, _time, _limit, _logger);

	private ValueTask<string> InvokeAsync(AuditOperationFilter filter, DeviceOperationContext? context = null, Func<string>? operation = null) =>
		filter.InvokeAsync(
			context ?? ContextOf(),
			_ =>
			{
				_time.Advance(TimeSpan.FromMilliseconds(250));
				return ValueTask.FromResult(operation?.Invoke() ?? "result");
			},
			Ct);

	private async Task WaitForTimersAsync(int count)
	{
		for (int i = 0; i < 2000 && _time.LiveTimerCount < count; i++)
		{
			await Task.Delay(1, Ct);
		}

		Assert.True(_time.LiveTimerCount >= count, $"only {_time.LiveTimerCount} timers were created.");
	}

	#region Construction and arguments

	/// <summary>
	/// Verifies that the arguments of the constructor and of a call are checked.
	/// </summary>
	[Fact]
	public async Task Arguments_AreChecked()
	{
		// Arrange
		RecordingAuditSink sink = new();
		AuditOperationFilter filter = Filter(sink);

		// Act and Assert
		Assert.Throws<ArgumentNullException>(() => new AuditOperationFilter(null!, _time, _limit));
		Assert.Throws<ArgumentNullException>(() => new AuditOperationFilter([sink, null!], _time, _limit));
		Assert.Throws<ArgumentNullException>(() => new AuditOperationFilter([sink], null!, _limit));
		_ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await filter.InvokeAsync<string>(null!, static _ => ValueTask.FromResult("x"), Ct));
		_ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await filter.InvokeAsync<string>(ContextOf(), null!, Ct));
	}

	#endregion

	#region One event for every kind and every end

	/// <summary>
	/// Verifies, for every kind of operation, that a success returns the result of the operation unchanged and writes exactly one event: the kind and the fields of the context, the start of the operation as the time, the
	/// time the operation took as the duration, the outcome Succeeded and no classification.
	/// </summary>
	/// <param name="kind">The kind of operation.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[MemberData(nameof(Kinds))]
	public async Task InvokeAsync_OnSuccess_WritesOneEventWithTheFieldsOfTheCall(DeviceOperationKind kind)
	{
		// Arrange
		RecordingAuditSink sink = new();
		DateTimeOffset started = _time.GetUtcNow();

		// Act
		string result = await InvokeAsync(Filter(sink), ContextOf(kind));

		// Assert
		Assert.Equal("result", result);
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(started, auditEvent.Timestamp);
		Assert.Equal(kind, auditEvent.Kind);
		Assert.Equal("device.example.com", auditEvent.Host);
		Assert.Equal(2200, auditEvent.Port);
		Assert.Equal("linux", auditEvent.DeviceType);
		Assert.Equal("cmdb-9", auditEvent.Identity);
		Assert.Equal("lab", auditEvent.CredentialDomain);
		Assert.Equal("ssh", auditEvent.TransportName);
		Assert.Equal(3, auditEvent.CommandCount);
		Assert.Equal(AuditOutcome.Succeeded, auditEvent.Outcome);
		Assert.Null(auditEvent.FailureKind);
		Assert.Equal(TimeSpan.FromMilliseconds(250), auditEvent.Duration);
		Assert.Empty(_logger.Events);
	}

	/// <summary>
	/// Verifies, for every kind of operation, that a failure of NetTiller writes exactly one event with the outcome Failed and the classification of the failure, and is thrown to the caller unchanged.
	/// </summary>
	/// <param name="kind">The kind of operation.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[MemberData(nameof(Kinds))]
	public async Task InvokeAsync_OnAFailureOfNetTiller_WritesOneEventWithItsClassification_AndRethrowsIt(DeviceOperationKind kind)
	{
		// Arrange
		RecordingAuditSink sink = new();
		DeviceAuthenticationException failure = new("login rejected for operator-name-4711");

		// Act
		DeviceAuthenticationException thrown = await Assert.ThrowsAsync<DeviceAuthenticationException>(async () => await InvokeAsync(Filter(sink), ContextOf(kind), () => throw failure));

		// Assert
		Assert.Same(failure, thrown);
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(kind, auditEvent.Kind);
		Assert.Equal(AuditOutcome.Failed, auditEvent.Outcome);
		Assert.Equal(NetTillerFailureKind.AuthenticationFailed, auditEvent.FailureKind);
		Assert.Equal(TimeSpan.FromMilliseconds(250), auditEvent.Duration);
		Assert.DoesNotContain("operator-name-4711", auditEvent.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies, for every kind of operation, that a refusal by another filter (an exception that is not one of NetTiller) writes exactly one event with the outcome Failed and no classification, and is thrown unchanged.
	/// </summary>
	/// <param name="kind">The kind of operation.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[MemberData(nameof(Kinds))]
	public async Task InvokeAsync_OnARefusal_WritesOneFailedEventWithoutAClassification_AndRethrowsIt(DeviceOperationKind kind)
	{
		// Arrange
		RecordingAuditSink sink = new();
		InvalidOperationException refusal = new("Changes are allowed from 02:00 to 04:00 UTC only.");

		// Act
		InvalidOperationException thrown = await Assert.ThrowsAsync<InvalidOperationException>(async () => await InvokeAsync(Filter(sink), ContextOf(kind), () => throw refusal));

		// Assert
		Assert.Same(refusal, thrown);
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Failed, auditEvent.Outcome);
		Assert.Null(auditEvent.FailureKind);
		Assert.DoesNotContain("02:00", auditEvent.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies, for every kind of operation, that a cancellation writes exactly one event, with the outcome Failed and no classification, and that the sink was given a token that is not cancelled, so the cancelled operation is
	/// recorded too.
	/// </summary>
	/// <param name="kind">The kind of operation.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[MemberData(nameof(Kinds))]
	public async Task InvokeAsync_OnACancellation_WritesOneEvent_WithATokenThatIsNotCancelled(DeviceOperationKind kind)
	{
		// Arrange
		RecordingAuditSink sink = new();
		using CancellationTokenSource cancel = new();

		// Act
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await Filter(sink).InvokeAsync<string>(
			ContextOf(kind),
			async token =>
			{
				await cancel.CancelAsync();
				token.ThrowIfCancellationRequested();
				return "unreachable";
			},
			cancel.Token));

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Failed, auditEvent.Outcome);
		Assert.Null(auditEvent.FailureKind);
		Assert.False(Assert.Single(sink.Tokens).IsCancellationRequested);
	}

	/// <summary>
	/// Verifies that a plain NetTiller exception is classified (as Unknown), where an exception of another family has no classification, and that the first NetTiller failure in a chain gives the classification.
	/// </summary>
	[Fact]
	public async Task InvokeAsync_ClassifiesTheFirstNetTillerFailureOfTheChain()
	{
		// Arrange
		RecordingAuditSink sink = new();
		AuditOperationFilter filter = Filter(sink);

		// Act
		_ = await Assert.ThrowsAsync<NetTillerException>(async () => await InvokeAsync(filter, operation: () => throw new NetTillerException("plain")));
		_ = await Assert.ThrowsAsync<InvalidOperationException>(async () => await InvokeAsync(filter, operation: () => throw new InvalidOperationException("wrapper", new DeviceBusyException("busy"))));
		_ = await Assert.ThrowsAsync<IOException>(async () => await InvokeAsync(filter, operation: () => throw new IOException("disk")));

		// Assert
		Assert.Equal([NetTillerFailureKind.Unknown, NetTillerFailureKind.DeviceBusy, null], sink.Events.Select(static auditEvent => auditEvent.FailureKind));
	}

	#endregion

	#region A dry run

	/// <summary>
	/// Verifies, for every kind of operation, that the event of a call that planned and wrote nothing carries the marker of a dry run, and is otherwise the event of a success: one event, the outcome Succeeded, no classification, no reason.
	/// </summary>
	/// <param name="kind">The kind of operation.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[MemberData(nameof(Kinds))]
	public async Task InvokeAsync_OnADryRun_WritesOneSucceededEventWithTheMarker(DeviceOperationKind kind)
	{
		// Arrange
		RecordingAuditSink sink = new();

		// Act
		string result = await InvokeAsync(Filter(sink), ContextOf(kind, dryRun: true));

		// Assert
		Assert.Equal("result", result);
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(kind, auditEvent.Kind);
		Assert.True(auditEvent.IsDryRun);
		Assert.Equal(AuditOutcome.Succeeded, auditEvent.Outcome);
		Assert.Null(auditEvent.FailureKind);
		Assert.Null(auditEvent.ReasonCode);
	}

	/// <summary>
	/// Verifies, for every kind of operation, that the event of a call that did not plan has no marker, so that the member tells a plan from a change.
	/// </summary>
	/// <param name="kind">The kind of operation.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[MemberData(nameof(Kinds))]
	public async Task InvokeAsync_OnARealRun_WritesOneEventWithoutTheMarker(DeviceOperationKind kind)
	{
		// Arrange
		RecordingAuditSink sink = new();

		// Act
		_ = await InvokeAsync(Filter(sink), ContextOf(kind));

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.False(auditEvent.IsDryRun);
		Assert.Equal(AuditOutcome.Succeeded, auditEvent.Outcome);
	}

	/// <summary>
	/// Verifies that the marker does not depend on how the call ended: a dry run that fails (a lost connection) is a Failed event with its classification and the marker, and is thrown to the caller unchanged.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_OnADryRunThatFails_WritesTheFailedEventWithTheMarker()
	{
		// Arrange
		RecordingAuditSink sink = new();
		DeviceAuthenticationException failure = new("login rejected");

		// Act
		DeviceAuthenticationException thrown = await Assert.ThrowsAsync<DeviceAuthenticationException>(async () => await InvokeAsync(Filter(sink), ContextOf(dryRun: true), () => throw failure));

		// Assert
		Assert.Same(failure, thrown);
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.True(auditEvent.IsDryRun);
		Assert.Equal(AuditOutcome.Failed, auditEvent.Outcome);
		Assert.Equal(NetTillerFailureKind.AuthenticationFailed, auditEvent.FailureKind);
	}

	/// <summary>
	/// Verifies that a dry run that governance refused is a Denied event with the reason code of the refusal and the marker, and that a refusal of a real run has no marker.
	/// </summary>
	/// <param name="dryRun">Whether the call planned and wrote nothing.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task InvokeAsync_OnARefusalByGovernance_WritesTheDeniedEvent_WithTheMarkerOfTheCall(bool dryRun)
	{
		// Arrange
		RecordingAuditSink sink = new();
		DeviceOperationContext context = ContextOf(dryRun: dryRun);

		// Act
		_ = await InvokeAsync(Filter(sink), context, () =>
		{
			context.NoteDenial("gate.readonly");
			return "result";
		});

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Denied, auditEvent.Outcome);
		Assert.Equal("gate.readonly", auditEvent.ReasonCode);
		Assert.Equal(dryRun, auditEvent.IsDryRun);
	}

	/// <summary>
	/// Verifies that the event of a request that a command policy refused, which is written through the path that skips the pipeline, carries the marker of the call: set for a dry run, and not set for a real run.
	/// </summary>
	/// <param name="dryRun">Whether the call planned and wrote nothing.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task RecordDeniedAsync_WritesTheDeniedEvent_WithTheMarkerOfTheCall(bool dryRun)
	{
		// Arrange
		RecordingAuditSink sink = new();
		DeviceOperationContext context = ContextOf(dryRun: dryRun);
		context.NoteDenial("policy.denied");

		// Act
		await Filter(sink).RecordDeniedAsync(context);

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Denied, auditEvent.Outcome);
		Assert.Equal("policy.denied", auditEvent.ReasonCode);
		Assert.Equal(dryRun, auditEvent.IsDryRun);
	}

	/// <summary>
	/// Verifies that a domain that fails closed marks both of its events of a dry run, the Started event that precedes the call and the event that records its end, and marks neither of a real run; the sequence and the outcomes are those of any call.
	/// </summary>
	/// <param name="dryRun">Whether the call planned and wrote nothing.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task InvokeAsync_WhenTheAuditFailsClosed_MarksTheStartedEventAndTheEndEvent_WithTheMarkerOfTheCall(bool dryRun)
	{
		// Arrange
		RecordingAuditSink sink = new();
		AuditOperationFilter filter = new([sink], _time, _limit, _logger, failureMode: AuditFailureMode.FailClosed);

		// Act
		_ = await InvokeAsync(filter, ContextOf(dryRun: dryRun));

		// Assert
		Assert.Equal([AuditOutcome.Started, AuditOutcome.Succeeded], sink.Events.Select(static auditEvent => auditEvent.Outcome));
		Assert.Equal([1L, 2L], sink.Events.Select(static auditEvent => auditEvent.Sequence));
		Assert.All(sink.Events, auditEvent => Assert.Equal(dryRun, auditEvent.IsDryRun));
	}

	#endregion

	#region A sink that misbehaves

	/// <summary>
	/// Verifies that a sink that throws, synchronously or through its task, or that is cancelled, does not change the result of a successful operation, and is logged once with the type of the exception and nothing else.
	/// </summary>
	/// <param name="mode">How the sink fails: <c>sync</c>, <c>async</c> or <c>cancelled</c>.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("sync")]
	[InlineData("async")]
	[InlineData("cancelled")]
	public async Task InvokeAsync_WhenTheSinkFails_ReturnsTheResult_AndLogsOnce(string mode)
	{
		// Arrange
		RecordingAuditSink sink = new();
		switch (mode)
		{
			case "sync":
				sink.ThrowsSynchronously = new IOException("disk /secret/path is full");
				break;
			case "async":
				sink.Faults = new IOException("disk /secret/path is full");
				break;
			default:
				sink.Faults = new OperationCanceledException("the store gave up");
				break;
		}

		// Act
		string result = await InvokeAsync(Filter(sink));

		// Assert
		Assert.Equal("result", result);
		LoggedEvent logged = Assert.Single(_logger.Events);
		Assert.Equal("AuditSinkFailed", logged.EventName);
		Assert.Equal(LogLevel.Warning, logged.Level);
		Assert.Equal(mode == "cancelled" ? "OperationCanceledException" : "IOException", logged.State["ExceptionType"]);
		Assert.DoesNotContain("secret", _logger.AllText, StringComparison.Ordinal);
		Assert.DoesNotContain("gave up", _logger.AllText, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a sink that fails does not replace the exception of a failed operation: the caller still gets the exception of the operation.
	/// </summary>
	[Fact]
	public async Task InvokeAsync_WhenTheSinkAndTheOperationFail_ThrowsTheExceptionOfTheOperation()
	{
		// Arrange
		RecordingAuditSink sink = new() { ThrowsSynchronously = new IOException("sink") };
		DeviceBusyException failure = new("busy");

		// Act
		DeviceBusyException thrown = await Assert.ThrowsAsync<DeviceBusyException>(async () => await InvokeAsync(Filter(sink), operation: () => throw failure));

		// Assert
		Assert.Same(failure, thrown);
		Assert.Single(sink.Events);
		Assert.Single(_logger.Events);
	}

	/// <summary>
	/// Verifies that a sink that never answers does not hold the operation longer than the bound: when the time of the bound has passed the result is returned and the timeout is logged.
	/// </summary>
	[Fact]
	public async Task InvokeAsync_WhenTheSinkNeverAnswers_ReturnsTheResultAtTheBound()
	{
		// Arrange
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		RecordingAuditSink sink = new() { Gate = gate.Task };
		Task<string> call = InvokeAsync(Filter(sink)).AsTask();
		await WaitForTimersAsync(1);

		// Act
		_time.Advance(_limit);
		string result = await call.WaitAsync(TimeSpan.FromSeconds(10), Ct);
		gate.SetResult();

		// Assert
		Assert.Equal("result", result);
		LoggedEvent logged = Assert.Single(_logger.Events);
		Assert.Equal("TimeoutException", logged.State["ExceptionType"]);
	}

	/// <summary>
	/// Verifies that the failure that comes later from a sink which was given up on at the bound is read and dropped: the runtime never reports it as an unobserved task exception. The test does not read the task itself,
	/// since reading it would hide a missing observer.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenTheAbandonedSinkFailsLater_ItsFailureIsReadAndDropped()
	{
		// Arrange
		using UnobservedFaultWatch watch = new(LATE_SINK_FAULT);

		// Act
		await GiveUpOnASinkThatFailsLaterAsync();
		await UnobservedFaultWatch.SettleAsync(Ct);

		// Assert
		Assert.Equal(0, watch.Count);
		Assert.Equal("TimeoutException", Assert.Single(_logger.Events).State["ExceptionType"]);
	}

	// The sink is given up on at the bound and then faults. Nothing here may keep the task of the write alive afterwards, so that the runtime can finalize it if nobody read its failure.
	[MethodImpl(MethodImplOptions.NoInlining)]
	private async Task GiveUpOnASinkThatFailsLaterAsync()
	{
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		RecordingAuditSink sink = new() { Gate = gate.Task, Faults = new IOException(LATE_SINK_FAULT) };
		Task<string> call = InvokeAsync(Filter(sink)).AsTask();
		await WaitForTimersAsync(1);
		_time.Advance(_limit);
		_ = await call.WaitAsync(TimeSpan.FromSeconds(10), Ct);
		gate.SetResult();
	}

	/// <summary>
	/// Verifies that the timer of the bound can fire after the write has ended, and the filter has disposed the source it cancels, without throwing. A callback of a timer that is already running is not stopped by the disposal
	/// of the timer, and an exception that leaves a timer callback ends the process.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenTheTimerOfTheBoundFiresAfterTheWriteEnded_DoesNotThrow()
	{
		// Arrange
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		RecordingAuditSink sink = new() { Gate = gate.Task };
		CapturingTimeProvider time = new();
		AuditOperationFilter filter = new([sink], time, _limit, _logger);
		Task<string> call = filter.InvokeAsync(ContextOf(), static _ => ValueTask.FromResult("result"), Ct).AsTask();
		Assert.True(time.HasCallback, "the filter did not create the timer of the bound.");

		// Act
		gate.SetResult();
		string result = await call.WaitAsync(TimeSpan.FromSeconds(10), Ct);
		Exception? thrown = Record.Exception(time.FireCapturedTimer);

		// Assert
		Assert.Equal("result", result);
		Assert.Null(thrown);
		Assert.Empty(_logger.Events);
	}

	/// <summary>
	/// Verifies that a sink that is still working when the filter starts to wait, and then finishes before the bound, costs nothing but the wait: the result is returned and nothing is logged.
	/// </summary>
	[Fact]
	public async Task InvokeAsync_WhenTheSinkAnswersWhileTheFilterWaits_ReturnsTheResultWithoutALog()
	{
		// Arrange
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		RecordingAuditSink sink = new() { Gate = gate.Task };
		Task<string> call = InvokeAsync(Filter(sink)).AsTask();
		await WaitForTimersAsync(1);

		// Act
		gate.SetResult();
		string result = await call.WaitAsync(TimeSpan.FromSeconds(10), Ct);

		// Assert
		Assert.Equal("result", result);
		Assert.Empty(_logger.Events);
		Assert.Equal(0, _time.LiveTimerCount);
	}

	/// <summary>
	/// Verifies that a sink that is still working when the filter starts to wait, and then fails before the bound, is logged with the type of its own exception and not as a timeout, and does not change the result.
	/// </summary>
	[Fact]
	public async Task InvokeAsync_WhenTheSinkFailsWhileTheFilterWaits_LogsItsOwnExceptionType()
	{
		// Arrange
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		RecordingAuditSink sink = new() { Gate = gate.Task, Faults = new IOException("the store failed") };
		Task<string> call = InvokeAsync(Filter(sink)).AsTask();
		await WaitForTimersAsync(1);

		// Act
		gate.SetResult();
		string result = await call.WaitAsync(TimeSpan.FromSeconds(10), Ct);

		// Assert
		Assert.Equal("result", result);
		LoggedEvent logged = Assert.Single(_logger.Events);
		Assert.Equal("IOException", logged.State["ExceptionType"]);
	}

	/// <summary>
	/// Verifies that a sink that is still working when the filter starts to wait, and then cancels itself before the bound, is logged as a cancellation and does not change the result.
	/// </summary>
	[Fact]
	public async Task InvokeAsync_WhenTheSinkCancelsWhileTheFilterWaits_LogsTheCancellation()
	{
		// Arrange
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		RecordingAuditSink sink = new() { Gate = gate.Task, Faults = new OperationCanceledException("the store gave up") };
		Task<string> call = InvokeAsync(Filter(sink)).AsTask();
		await WaitForTimersAsync(1);

		// Act
		gate.SetResult();
		string result = await call.WaitAsync(TimeSpan.FromSeconds(10), Ct);

		// Assert
		Assert.Equal("result", result);
		Assert.Equal("OperationCanceledException", Assert.Single(_logger.Events).State["ExceptionType"]);
	}

	/// <summary>
	/// Verifies that a bound that is not positive is replaced by the default of the sessions, so a misconfiguration does not give a sink no time or all the time.
	/// </summary>
	[Fact]
	public async Task InvokeAsync_WithABoundThatIsNotPositive_UsesTheDefaultBound()
	{
		// Arrange
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		RecordingAuditSink sink = new() { Gate = gate.Task };
		Task<string> call = new AuditOperationFilter([sink], _time, TimeSpan.Zero, _logger).InvokeAsync(ContextOf(), static _ => ValueTask.FromResult("result"), Ct).AsTask();
		await WaitForTimersAsync(1);

		// Act
		_time.Advance(TimeSpan.FromSeconds(9));
		bool doneEarly = call.IsCompleted;
		_time.Advance(TimeSpan.FromSeconds(1));
		string result = await call.WaitAsync(TimeSpan.FromSeconds(10), Ct);
		gate.SetResult();

		// Assert
		Assert.False(doneEarly);
		Assert.Equal("result", result);
	}

	/// <summary>
	/// Verifies that the sink gets a token that is cancelled at the bound, so a sink that waits for something can stop.
	/// </summary>
	[Fact]
	public async Task InvokeAsync_GivesTheSinkATokenThatEndsAtTheBound()
	{
		// Arrange
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		RecordingAuditSink sink = new() { Gate = gate.Task };
		Task<string> call = InvokeAsync(Filter(sink)).AsTask();
		await WaitForTimersAsync(1);
		CancellationToken token = Assert.Single(sink.Tokens);

		// Act
		bool beforeTheBound = token.IsCancellationRequested;
		_time.Advance(_limit);
		_ = await call.WaitAsync(TimeSpan.FromSeconds(10), Ct);

		// Assert
		Assert.False(beforeTheBound);
		Assert.True(token.IsCancellationRequested);
		gate.SetResult();
	}

	/// <summary>
	/// Verifies that a sink that answers at once costs no timer.
	/// </summary>
	[Fact]
	public async Task InvokeAsync_WithASinkThatAnswersAtOnce_CreatesNoTimer()
	{
		// Arrange
		RecordingAuditSink sink = new();

		// Act
		_ = await InvokeAsync(Filter(sink));

		// Assert
		Assert.Equal(0, _time.LiveTimerCount);
	}

	#endregion

	#region Several sinks

	/// <summary>
	/// Verifies that every sink gets the event, in registration order, and that all of them get the same event.
	/// </summary>
	[Fact]
	public async Task InvokeAsync_CallsEverySinkInRegistrationOrder()
	{
		// Arrange
		EventLog log = new();
		RecordingAuditSink first = new() { Log = log, Name = "first" };
		RecordingAuditSink second = new() { Log = log, Name = "second" };
		RecordingAuditSink third = new() { Log = log, Name = "third" };

		// Act
		_ = await InvokeAsync(Filter(first, second, third));

		// Assert
		Assert.Equal(["first", "second", "third"], log.Events);
		Assert.Same(first.Events[0], second.Events[0]);
		Assert.Same(first.Events[0], third.Events[0]);
	}

	/// <summary>
	/// Verifies that a sink that fails does not keep the sinks after it from the event, and that a sink that hangs costs one bound for all of them, not one for each.
	/// </summary>
	[Fact]
	public async Task InvokeAsync_WhenOneSinkFails_TheOthersStillGetTheEvent_WithinOneBound()
	{
		// Arrange
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		RecordingAuditSink broken = new() { ThrowsSynchronously = new IOException("sink") };
		RecordingAuditSink slow = new() { Gate = gate.Task };
		RecordingAuditSink slowToo = new() { Gate = gate.Task };
		RecordingAuditSink good = new();
		Task<string> call = InvokeAsync(Filter(broken, slow, slowToo, good)).AsTask();
		await WaitForTimersAsync(1);

		// Act
		_time.Advance(_limit);
		string result = await call.WaitAsync(TimeSpan.FromSeconds(10), Ct);
		gate.SetResult();

		// Assert
		Assert.Equal("result", result);
		Assert.Single(good.Events);
		Assert.Single(slowToo.Events);
		Assert.Equal(3, _logger.Events.Count);
	}

	#endregion

	// A clock whose timers never fire by themselves: the test fires the callback of the timer of the bound at the moment it chooses.
	private sealed class CapturingTimeProvider : TimeProvider
	{
		private TimerCallback? _callback;

		private object? _state;

		public bool HasCallback => _callback is not null;

		public void FireCapturedTimer() => _callback!(_state);

		public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
		{
			_callback = callback;
			_state = state;
			return new InertTimer();
		}

		private sealed class InertTimer : ITimer
		{
			public bool Change(TimeSpan dueTime, TimeSpan period) => true;

			public void Dispose()
			{
			}

			public ValueTask DisposeAsync() => ValueTask.CompletedTask;
		}
	}
}
