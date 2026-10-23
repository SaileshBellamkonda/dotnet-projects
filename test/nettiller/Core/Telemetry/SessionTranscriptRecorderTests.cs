// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Tests of <see cref="SessionTranscriptRecorder"/>: what is recorded, how secrets are masked and held back, the state events, and what a transcript that cannot be kept does to the session.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SessionTranscriptRecorderTests
{
	private const string MASK = SecretSet.MASK;

	private readonly ManualTimeProvider _time = new();

	private readonly EventLogger _logger = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static SecretSet Secrets => new(TestSessions.PASSWORD, TestSessions.SECRET);

	private DeviceConnectionOptions Options(RecordingTranscriptSink? sink = null, bool recordWrites = false, TextWriter? writer = null, Guid? sessionId = null, bool disposeWriter = false) =>
		new()
		{
			Host = "device.example.com",
			Port = 22,
			DeviceType = "generic",
			TimeProvider = _time,
			Logger = _logger,
			TranscriptSink = sink,
			TranscriptWriter = writer,
			TranscriptRecordsWrites = recordWrites,
			DisposeTranscriptWriter = disposeWriter,
			SessionId = sessionId,
		};

	private async Task<SessionTranscriptRecorder> OpenAsync(RecordingTranscriptSink sink, bool recordWrites = false) =>
		(await SessionTranscriptRecorder.OpenAsync(Options(sink, recordWrites), Secrets, Ct))!;

	/// <summary>
	/// Verifies that a session with neither a sink nor a writer has no recorder.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithoutASinkOrAWriter_ReturnsNull()
	{
		// Arrange
		DeviceConnectionOptions options = Options();

		// Act
		SessionTranscriptRecorder? recorder = await SessionTranscriptRecorder.OpenAsync(options, Secrets, Ct);

		// Assert
		Assert.Null(recorder);
	}

	/// <summary>
	/// Verifies that a sink and a writer together are refused: the transcript would have two owners.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithASinkAndAWriter_Throws()
	{
		// Arrange
		using StringWriter writer = new();
		DeviceConnectionOptions options = Options(new RecordingTranscriptSink(), writer: writer);

		// Act
		ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(async () => await SessionTranscriptRecorder.OpenAsync(options, Secrets, Ct));

		// Assert
		Assert.Equal("options", error.ParamName);
	}

	/// <summary>
	/// Verifies that the sink is opened with the identifier the options carry, and with a version 7 identifier of the clock when they carry none.
	/// </summary>
	[Fact]
	public async Task OpenAsync_GivesTheSinkTheSessionIdOfTheOptionsOrANewVersion7Id()
	{
		// Arrange
		Guid given = Guid.CreateVersion7();
		RecordingTranscriptSink named = new();
		RecordingTranscriptSink generated = new();

		// Act
		_ = await SessionTranscriptRecorder.OpenAsync(Options(named, sessionId: given), Secrets, Ct);
		_ = await SessionTranscriptRecorder.OpenAsync(Options(generated), Secrets, Ct);

		// Assert
		TranscriptSessionInfo info = Assert.Single(named.Opened);
		Assert.Equal(given, info.SessionId);
		Assert.Equal("generic", info.DeviceType);
		Assert.Equal(7, Assert.Single(generated.Opened).SessionId.Version);
	}

	/// <summary>
	/// Verifies that a sink that cannot open fails the session with the fixed message, nothing of the exception, and no device was touched.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheSinkThrows_FailsWithTheFixedMessageAndNoCauseText()
	{
		// Arrange
		RecordingTranscriptSink sink = new() { OpenFailure = new IOException("disk /var/secret-path/login-p4ssword is full") };
		DeviceConnectionOptions options = Options(sink);

		// Act
		NetTillerException error = await Assert.ThrowsAsync<NetTillerException>(async () => await SessionTranscriptRecorder.OpenAsync(options, Secrets, Ct));

		// Assert
		Assert.Equal(SessionTranscriptRecorder.FAILURE_MESSAGE, error.Message);
		Assert.Null(error.InnerException);
		Assert.False(error.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, error.DeviceStateImpact);
		Assert.DoesNotContain("secret-path", _logger.AllText, StringComparison.Ordinal);
		Assert.DoesNotContain(TestSessions.PASSWORD, _logger.AllText, StringComparison.Ordinal);
		LoggedEvent logged = Assert.Single(_logger.Events);
		Assert.Equal("TranscriptUnavailable", logged.EventName);
	}

	/// <summary>
	/// Verifies that the secrets of the session are masked in what is read.
	/// </summary>
	[Fact]
	public async Task ReadAsync_MasksThePasswordAndTheSecret()
	{
		// Arrange
		RecordingTranscriptSink sink = new();
		SessionTranscriptRecorder recorder = await OpenAsync(sink);

		// Act
		await recorder.ReadAsync($"echo {TestSessions.PASSWORD} and {TestSessions.SECRET} done");
		await recorder.DisposeAsync();

		// Assert
		Assert.Equal($"echo {MASK} and {MASK} done", sink.Transcript.ReadText);
	}

	/// <summary>
	/// Verifies that a secret cut by the end of a read is held back and masked whole, and that no fragment of it is released before.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WithASecretSplitAcrossReads_ReleasesNoFragment()
	{
		// Arrange
		RecordingTranscriptSink sink = new();
		SessionTranscriptRecorder recorder = await OpenAsync(sink);

		// Act
		await recorder.ReadAsync("abc login-p4");
		string afterFirst = sink.Transcript.ReadText;
		await recorder.ReadAsync("ssword xyz");
		await recorder.DisposeAsync();

		// Assert
		Assert.Equal("abc ", afterFirst);
		Assert.Equal($"abc {MASK} xyz", sink.Transcript.ReadText);
	}

	/// <summary>
	/// Verifies that what the close finds held back is masked whole.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WithAHeldBackFragment_MasksIt()
	{
		// Arrange
		RecordingTranscriptSink sink = new();
		SessionTranscriptRecorder recorder = await OpenAsync(sink);
		await recorder.ReadAsync("value s3c");

		// Act
		await recorder.DisposeAsync();

		// Assert
		Assert.Equal($"value {MASK}", sink.Transcript.ReadText);
	}

	/// <summary>
	/// Verifies that an empty read records nothing.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WithEmptyText_RecordsNothing()
	{
		// Arrange
		RecordingTranscriptSink sink = new();
		SessionTranscriptRecorder recorder = await OpenAsync(sink);

		// Act
		await recorder.ReadAsync(string.Empty);

		// Assert
		Assert.Empty(sink.Transcript.Entries);
	}

	/// <summary>
	/// Verifies that the offset of an entry is the time since the session started on the clock of the session.
	/// </summary>
	[Fact]
	public async Task ReadAsync_StampsTheEntryWithTheTimeSinceTheStart()
	{
		// Arrange
		RecordingTranscriptSink sink = new();
		SessionTranscriptRecorder recorder = await OpenAsync(sink);
		_time.Advance(TimeSpan.FromMilliseconds(1500));

		// Act
		await recorder.ReadAsync("hello");

		// Assert
		Assert.Equal(TimeSpan.FromMilliseconds(1500), Assert.Single(sink.Transcript.Entries).Offset);
	}

	/// <summary>
	/// Verifies that writes are recorded only when the session records writes, and that a write is masked like a read.
	/// </summary>
	/// <param name="recordWrites">Whether the session records writes.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task WriteAsync_RecordsOnlyWhenWritesAreRecorded(bool recordWrites)
	{
		// Arrange
		RecordingTranscriptSink sink = new();
		SessionTranscriptRecorder recorder = await OpenAsync(sink, recordWrites);

		// Act
		await recorder.WriteAsync($"show {TestSessions.SECRET}\n");

		// Assert
		Assert.Equal(recordWrites ? $"show {MASK}\n" : string.Empty, sink.Transcript.WriteText);
	}

	/// <summary>
	/// Verifies that the writes of the end of the session are recorded although writes are not, and are still masked.
	/// </summary>
	[Fact]
	public async Task WriteAsync_AfterBeginFinal_RecordsTheLogout()
	{
		// Arrange
		RecordingTranscriptSink sink = new();
		SessionTranscriptRecorder recorder = await OpenAsync(sink);
		await recorder.WriteAsync("show clock\n");

		// Act
		recorder.BeginFinal();
		await recorder.WriteAsync("exit\n");

		// Assert
		Assert.Equal("exit\n", sink.Transcript.WriteText);
	}

	/// <summary>
	/// Verifies that a typed secret is recorded as the mask and the line end, even a secret too short to be masked in running text.
	/// </summary>
	[Fact]
	public async Task WriteSecretAsync_RecordsTheMaskWhateverTheSecret()
	{
		// Arrange
		RecordingTranscriptSink sink = new();
		SessionTranscriptRecorder recorder = (await SessionTranscriptRecorder.OpenAsync(Options(sink, recordWrites: true), new SecretSet("ab", null), Ct))!;

		// Act
		await recorder.WriteSecretAsync("\n");

		// Assert
		Assert.Equal($"{MASK}\n", sink.Transcript.WriteText);
	}

	/// <summary>
	/// Verifies that a typed secret is not recorded when writes are not.
	/// </summary>
	[Fact]
	public async Task WriteSecretAsync_WhenWritesAreNotRecorded_RecordsNothing()
	{
		// Arrange
		RecordingTranscriptSink sink = new();
		SessionTranscriptRecorder recorder = await OpenAsync(sink);

		// Act
		await recorder.WriteSecretAsync("\n");

		// Assert
		Assert.Empty(sink.Transcript.Entries);
	}

	/// <summary>
	/// Verifies that a failure is recorded as its sanitized description: the type, never the message.
	/// </summary>
	[Fact]
	public async Task ErrorAsync_RecordsTheTypeAndNotTheMessage()
	{
		// Arrange
		RecordingTranscriptSink sink = new();
		SessionTranscriptRecorder recorder = await OpenAsync(sink);

		// Act
		await recorder.ErrorAsync(new InvalidOperationException($"the device said {TestSessions.PASSWORD}"));

		// Assert
		TranscriptEntry entry = Assert.Single(sink.Transcript.Entries);
		Assert.Equal(TranscriptDirection.Error, entry.Direction);
		Assert.Equal("InvalidOperationException", entry.Text);
	}

	/// <summary>
	/// Verifies that the classification of a NetTiller failure is recorded with its fixed message.
	/// </summary>
	[Fact]
	public async Task ErrorAsync_WithANetTillerFailure_RecordsItsClassification()
	{
		// Arrange
		RecordingTranscriptSink sink = new();
		SessionTranscriptRecorder recorder = await OpenAsync(sink);

		// Act
		await recorder.ErrorAsync(new DeviceReadTimeoutException("The read timed out."));

		// Assert
		string text = Assert.Single(sink.Transcript.Entries).Text!;
		Assert.StartsWith("DeviceReadTimeoutException [ReadTimeout, retriable=True", text, StringComparison.Ordinal);
		Assert.Contains("The read timed out.", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the same failure is recorded once, however many layers report it.
	/// </summary>
	[Fact]
	public async Task ErrorAsync_WithTheSameFailureTwice_RecordsItOnce()
	{
		// Arrange
		RecordingTranscriptSink sink = new();
		SessionTranscriptRecorder recorder = await OpenAsync(sink);
		TimeoutException failure = new("late");

		// Act
		await recorder.ErrorAsync(failure);
		await recorder.ErrorAsync(failure);

		// Assert
		_ = Assert.Single(sink.Transcript.Entries);
	}

	/// <summary>
	/// Verifies that the close records the end of the session, disposes the transcript once, and that a second close does nothing.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_RecordsTheCloseOnceAndDisposesTheTranscript()
	{
		// Arrange
		RecordingTranscriptSink sink = new();
		SessionTranscriptRecorder recorder = await OpenAsync(sink);

		// Act
		await recorder.DisposeAsync();
		await recorder.DisposeAsync();

		// Assert
		TranscriptEntry entry = Assert.Single(sink.Transcript.Entries);
		Assert.Equal(TranscriptDirection.Close, entry.Direction);
		Assert.Null(entry.Text);
		Assert.Equal(1, sink.Transcript.Disposals);
	}

	/// <summary>
	/// Verifies that nothing is recorded after the close.
	/// </summary>
	[Fact]
	public async Task ReadAsync_AfterTheClose_RecordsNothing()
	{
		// Arrange
		RecordingTranscriptSink sink = new();
		SessionTranscriptRecorder recorder = await OpenAsync(sink);
		await recorder.DisposeAsync();

		// Act
		await recorder.ReadAsync("too late");

		// Assert
		Assert.DoesNotContain(sink.Transcript.Entries, static entry => entry.Direction == TranscriptDirection.Read);
	}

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

	private DeviceConnectionOptions OptionsWith(ISessionTranscriptSink sink) =>
		new() { Host = "device.example.com", Port = 22, DeviceType = "generic", Transport = TransportDescriptor.ForSshLike(), TimeProvider = _time, Logger = _logger, TranscriptSink = sink };

	private sealed class FailingDisposeSink : ISessionTranscriptSink
	{
		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The recorder under test disposes the transcript.")]
		public ValueTask<ISessionTranscript> OpenAsync(TranscriptSessionInfo session, CancellationToken cancellationToken = default) => ValueTask.FromResult<ISessionTranscript>(new FailingDisposeTranscript());
	}

	private sealed class FailingDisposeTranscript : ISessionTranscript
	{
		public ValueTask AppendAsync(TranscriptEntry entry, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask DisposeAsync() => throw new IOException("close failed");
	}
}
