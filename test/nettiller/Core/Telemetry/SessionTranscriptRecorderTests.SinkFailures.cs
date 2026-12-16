// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core.Telemetry;

public sealed partial class SessionTranscriptRecorderTests
{
	/// <summary>
	/// Verifies that a sink that throws fails the session once, with the fixed message, nothing of the exception, and that later calls are silent.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WhenTheSinkThrows_FailsOnceWithTheFixedMessage()
	{
		// Arrange
		RecordingTranscriptSink sink = new();
		sink.Transcript.FailAppend = static _ => new IOException("no space left on /var/secret-path");
		SessionTranscriptRecorder recorder = await OpenAsync(sink);

		// Act
		NetTillerException error = await Assert.ThrowsAsync<NetTillerException>(async () => await recorder.ReadAsync("first"));
		await recorder.ReadAsync("second");
		await recorder.WriteSecretAsync("\n");

		// Assert
		Assert.Equal(SessionTranscriptRecorder.FAILURE_MESSAGE, error.Message);
		Assert.Null(error.InnerException);
		Assert.False(error.IsRetriable);
		Assert.DoesNotContain("secret-path", _logger.AllText, StringComparison.Ordinal);
		LoggedEvent logged = Assert.Single(_logger.Events);
		Assert.Equal("TranscriptUnavailable", logged.EventName);
		Assert.Equal("IOException", logged.State["ExceptionType"]);
	}

	/// <summary>
	/// Verifies that a transcript that keeps a failure of its store to itself still fails the session, once.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WhenTheTranscriptReportsAFault_FailsOnce()
	{
		// Arrange
		RecordingTranscriptSink sink = new();
		SessionTranscriptRecorder recorder = await OpenAsync(sink);
		sink.Transcript.IsFaulted = true;

		// Act
		NetTillerException error = await Assert.ThrowsAsync<NetTillerException>(async () => await recorder.ReadAsync("first"));
		await recorder.ReadAsync("second");

		// Assert
		Assert.Equal(SessionTranscriptRecorder.FAILURE_MESSAGE, error.Message);
	}

	/// <summary>
	/// Verifies that a failure of the transcript while a write is recorded fails the session too.
	/// </summary>
	[Fact]
	public async Task WriteAsync_WhenTheSinkThrows_Fails()
	{
		// Arrange
		RecordingTranscriptSink sink = new();
		sink.Transcript.FailAppend = static _ => new IOException();
		SessionTranscriptRecorder recorder = await OpenAsync(sink, recordWrites: true);

		// Act
		NetTillerException error = await Assert.ThrowsAsync<NetTillerException>(async () => await recorder.WriteAsync("show clock\n"));

		// Assert
		Assert.Equal(SessionTranscriptRecorder.FAILURE_MESSAGE, error.Message);
	}

	/// <summary>
	/// Verifies that a failure found while the session closes is only logged: a close never throws and the logout must still be sent.
	/// </summary>
	[Fact]
	public async Task WriteAsync_AfterBeginFinal_WhenTheSinkThrows_DoesNotThrow()
	{
		// Arrange
		RecordingTranscriptSink sink = new();
		SessionTranscriptRecorder recorder = await OpenAsync(sink);
		recorder.BeginFinal();
		sink.Transcript.FailAppend = static _ => new IOException();

		// Act
		await recorder.WriteAsync("exit\n");
		await recorder.WriteAsync("again\n");

		// Assert
		Assert.Empty(sink.Transcript.Entries);
		_ = Assert.Single(_logger.Events);
	}

	/// <summary>
	/// Verifies that the failure of an error entry is not raised: the failure the caller is reporting stays the one it sees.
	/// </summary>
	[Fact]
	public async Task ErrorAsync_WhenTheSinkThrows_DoesNotThrowAndTheFailureIsNotRaisedLater()
	{
		// Arrange
		RecordingTranscriptSink sink = new();
		SessionTranscriptRecorder recorder = await OpenAsync(sink);
		sink.Transcript.FailAppend = static _ => new IOException();

		// Act
		await recorder.ErrorAsync(new TimeoutException());
		await recorder.ReadAsync("later");

		// Assert
		Assert.Empty(sink.Transcript.Entries);
	}

	/// <summary>
	/// Verifies that a transcript that fails to dispose is logged and never thrown.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheTranscriptCannotBeDisposed_LogsAndDoesNotThrow()
	{
		// Arrange
		FailingDisposeSink sink = new();
		SessionTranscriptRecorder recorder = (await SessionTranscriptRecorder.OpenAsync(OptionsWith(sink), Secrets, Ct))!;

		// Act
		await recorder.DisposeAsync();

		// Assert
		LoggedEvent logged = Assert.Single(_logger.Events);
		Assert.Equal("TranscriptUnavailable", logged.EventName);
	}
}
