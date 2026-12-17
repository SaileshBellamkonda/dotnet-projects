// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Core.Governance;

public sealed partial class AuditOperationFilterTests
{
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
}
