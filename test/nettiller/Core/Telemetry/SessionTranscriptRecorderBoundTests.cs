// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Tests of the time bound on the calls of a <see cref="SessionTranscriptRecorder"/> to its sink: a sink that never answers fails the transcript after the close timeout of the session, once, and never holds a caller longer.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SessionTranscriptRecorderBoundTests
{
	private static readonly TimeSpan _limit = TimeSpan.FromSeconds(3);

	private static readonly TimeSpan _step = TimeSpan.FromSeconds(1);

	private readonly ManualTimeProvider _time = new();

	private readonly EventLogger _logger = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static SecretSet Secrets => new(TestSessions.PASSWORD, TestSessions.SECRET);

	private DeviceConnectionOptions Options(RecordingTranscriptSink sink, bool recordWrites) =>
		new()
		{
			Host = "device.example.com",
			Port = 22,
			DeviceType = "generic",
			Transport = TransportDescriptor.ForSshLike(),
			TimeProvider = _time,
			Logger = _logger,
			TranscriptSink = sink,
			TranscriptRecordsWrites = recordWrites,
			SessionCloseTimeout = _limit,
		};

	private async Task<(SessionTranscriptRecorder Recorder, RecordingTranscriptSink Sink)> OpenHangingAsync(bool recordWrites = false)
	{
		RecordingTranscriptSink sink = new();
		SessionTranscriptRecorder recorder = (await SessionTranscriptRecorder.OpenAsync(Options(sink, recordWrites), Secrets, Ct))!;
		sink.Transcript.AppendGate = new TaskCompletionSource().Task;
		return (recorder, sink);
	}

	private async Task AssertFailedOnceAsync(Task call)
	{
		Assert.True(call.IsCompleted, "The call is still waiting for the sink after the close timeout and more.");
		NetTillerException error = await Assert.ThrowsAsync<NetTillerException>(() => call);
		Assert.Equal(SessionTranscriptRecorder.FAILURE_MESSAGE, error.Message);
		Assert.Null(error.InnerException);
		Assert.True(_time.Elapsed >= _limit);
		LoggedEvent logged = Assert.Single(_logger.Events);
		Assert.Equal("TranscriptUnavailable", logged.EventName);
		Assert.Equal(TranscriptFailureCause.Write, logged.State["Cause"]);
		Assert.Equal("TimeoutException", logged.State["ExceptionType"]);
	}

	/// <summary>
	/// Verifies that a read recorded on a sink that never answers fails with the fixed message after the close timeout, and logs the loss of the transcript once.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WhenTheSinkNeverReturns_FailsWithTheFixedMessageAfterTheCloseTimeout()
	{
		// Arrange
		(SessionTranscriptRecorder recorder, _) = await OpenHangingAsync();

		// Act
		Task read = recorder.ReadAsync("some output").AsTask();
		await _time.AdvanceUntilCompletedAsync(read, _step, maxSteps: 50);

		// Assert
		await AssertFailedOnceAsync(read);
	}

	/// <summary>
	/// Verifies that a recorded write fails the same way when the sink never answers.
	/// </summary>
	[Fact]
	public async Task WriteAsync_WhenTheSinkNeverReturns_FailsWithTheFixedMessageAfterTheCloseTimeout()
	{
		// Arrange
		(SessionTranscriptRecorder recorder, _) = await OpenHangingAsync(recordWrites: true);

		// Act
		Task write = recorder.WriteAsync("show version\n").AsTask();
		await _time.AdvanceUntilCompletedAsync(write, _step, maxSteps: 50);

		// Assert
		await AssertFailedOnceAsync(write);
	}

	/// <summary>
	/// Verifies that a call that waits behind the call stuck in the sink is released when that call gives up, and does not fail again: the session ends once.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WhenAnotherCallIsStuckInTheSink_WaitsForItsBoundAndDoesNotFailAgain()
	{
		// Arrange
		(SessionTranscriptRecorder recorder, RecordingTranscriptSink sink) = await OpenHangingAsync();
		Task first = recorder.ReadAsync("first").AsTask();
		Task second = recorder.ReadAsync("second").AsTask();

		// Act
		await _time.AdvanceUntilCompletedAsync(first, _step, maxSteps: 50);
		await AssertFailedOnceAsync(first);
		await second.WaitAsync(TimeSpan.FromSeconds(5), Ct);

		// Assert
		Assert.True(second.IsCompletedSuccessfully);
		Assert.Empty(sink.Transcript.Entries);
		Assert.True(_time.Elapsed < 2 * _limit);
	}

	/// <summary>
	/// Verifies that the record of an error returns after the close timeout when the sink never answers, and does not throw: the failure the caller is reporting stays the one it sees.
	/// </summary>
	[Fact]
	public async Task ErrorAsync_WhenTheSinkNeverReturns_ReturnsAfterTheCloseTimeoutWithoutThrowing()
	{
		// Arrange
		(SessionTranscriptRecorder recorder, _) = await OpenHangingAsync();

		// Act
		Task error = recorder.ErrorAsync(new TimeoutException("the read timed out")).AsTask();
		await _time.AdvanceUntilCompletedAsync(error, _step, maxSteps: 50);

		// Assert
		Assert.True(error.IsCompletedSuccessfully);
		Assert.True(_time.Elapsed >= _limit);
		await recorder.ReadAsync("later");
	}

	/// <summary>
	/// Verifies that closing the recorder while the sink never answers returns after one close timeout and does not throw, whether or not a fragment is held back: the entry of the close is not tried on a sink that just failed.
	/// </summary>
	/// <param name="heldBack">Whether the text of an earlier read ends in what could still become a secret.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task DisposeAsync_WhenTheSinkNeverReturns_ReturnsAfterOneCloseTimeoutWithoutThrowing(bool heldBack)
	{
		// Arrange
		RecordingTranscriptSink sink = new();
		SessionTranscriptRecorder recorder = (await SessionTranscriptRecorder.OpenAsync(Options(sink, recordWrites: false), Secrets, Ct))!;
		await recorder.ReadAsync(heldBack ? "value s3c" : "value");
		sink.Transcript.AppendGate = new TaskCompletionSource().Task;

		// Act
		Task close = recorder.DisposeAsync().AsTask();
		await _time.AdvanceUntilCompletedAsync(close, _step, maxSteps: 50);

		// Assert
		Assert.True(close.IsCompletedSuccessfully);
		Assert.True(_time.Elapsed >= _limit);
		Assert.True(_time.Elapsed < 2 * _limit);
		LoggedEvent logged = Assert.Single(_logger.Events);
		Assert.Equal("TranscriptUnavailable", logged.EventName);
		Assert.Equal("TimeoutException", logged.State["ExceptionType"]);
	}

	/// <summary>
	/// Verifies that a sink that answers inside the bound records the text as before, and that nothing is logged.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WhenTheSinkAnswersWithinTheBound_RecordsTheText()
	{
		// Arrange
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		RecordingTranscriptSink sink = new();
		SessionTranscriptRecorder recorder = (await SessionTranscriptRecorder.OpenAsync(Options(sink, recordWrites: false), Secrets, Ct))!;
		sink.Transcript.AppendGate = gate.Task;

		// Act
		Task read = recorder.ReadAsync("some output").AsTask();
		_time.Advance(_step);
		gate.SetResult();
		await read.WaitAsync(TimeSpan.FromSeconds(5), Ct);
		_time.Advance(2 * _limit);

		// Assert
		Assert.Equal("some output", sink.Transcript.ReadText);
		Assert.Empty(_logger.Events);
	}
}
