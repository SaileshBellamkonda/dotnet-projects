// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the transcript a <see cref="DeviceSession"/> writes through a sink: what it records from the login on, the writes, the logout, the failures, the close, and what happens when the transcript cannot be kept.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceSessionTranscriptTests
{
	private readonly ManualTimeProvider _time = new();

	private readonly RecordingTranscriptSink _sink = new();

	private static CancellationToken Ct => TestSessions.Token;

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport, CiscoIosScript Device)> OpenIosAsync(bool recordWrites = false, Guid? sessionId = null)
	{
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceConnectionOptions options = TestSessions.Options("cisco_ios", _time, transcriptRecordsWrites: recordWrites, transcriptSink: _sink, sessionId: sessionId);
		return (await TestSessions.OpenAsync(transport, options), transport, device);
	}

	/// <summary>
	/// Verifies that the sink is opened with the identifier of the options and the device type, and that what the device printed while the session was prepared is part of the transcript.
	/// </summary>
	[Fact]
	public async Task CreateAsync_WithASink_OpensTheTranscriptAndRecordsThePreparation()
	{
		// Arrange
		Guid id = Guid.CreateVersion7();

		// Act
		(DeviceSession session, _, _) = await OpenIosAsync(sessionId: id);
		await using DeviceSession scope = session;

		// Assert
		TranscriptSessionInfo info = Assert.Single(_sink.Opened);
		Assert.Equal(id, info.SessionId);
		Assert.Equal("cisco_ios", info.DeviceType);
		Assert.Contains("router#", _sink.Transcript.ReadText, StringComparison.Ordinal);
		Assert.Contains("terminal width 511", _sink.Transcript.ReadText, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the reply of a command is recorded and the command is not, until writes are recorded.
	/// </summary>
	/// <param name="recordWrites">Whether the session records writes.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendCommandAsync_RecordsTheReply_AndTheCommandOnlyWhenWritesAreRecorded(bool recordWrites)
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync(recordWrites);
		await using DeviceSession scope = session;
		device.ShowOutputs["show version"] = ["IOS 15.2"];

		// Act
		_ = await session.SendCommandAsync("show version", null, Ct);

		// Assert
		Assert.Contains("IOS 15.2", _sink.Transcript.ReadText, StringComparison.Ordinal);
		Assert.Equal(recordWrites, _sink.Transcript.WriteText.Contains("show version\n", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a typed password is recorded as the mask when writes are recorded, and never as the password.
	/// </summary>
	[Fact]
	public async Task WritePasswordAsync_WhenWritesAreRecorded_RecordsTheMask()
	{
		// Arrange
		(DeviceSession session, _, _) = await OpenIosAsync(recordWrites: true);
		await using DeviceSession scope = session;

		// Act
		await session.WritePasswordAsync(cancellationToken: Ct);

		// Assert
		Assert.Contains("********\n", _sink.Transcript.WriteText, StringComparison.Ordinal);
		Assert.DoesNotContain(TestSessions.PASSWORD, _sink.Transcript.WriteText, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the logout is recorded although writes are not, that it is the last write, and that the close entry comes after it.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_RecordsTheLogoutAndTheClose_EvenWhenWritesAreNotRecorded()
	{
		// Arrange
		(DeviceSession session, _, _) = await OpenIosAsync();

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.EndsWith("exit\n", _sink.Transcript.WriteText, StringComparison.Ordinal);
		Assert.Equal(TranscriptDirection.Close, _sink.Transcript.Entries[^1].Direction);
		Assert.Equal(1, _sink.Transcript.Disposals);
	}

	/// <summary>
	/// Verifies that a chunk of text is recorded once, although the engine keeps it for a later read.
	/// </summary>
	[Fact]
	public async Task ReadAsync_AfterAPause_RecordsEachChunkOnce()
	{
		// Arrange
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, string.Empty);
		transport.On("\n", string.Empty);
		DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("generic", _time, transcriptSink: _sink));
		await using DeviceSession scope = session;
		_ = transport.Emit("abc");
		await session.PauseAsync(TimeSpan.FromMilliseconds(10), Ct);
		_ = transport.Emit("def");

		// Act
		string text = await session.ReadAsync(Ct);

		// Assert
		Assert.Equal("abcdef", text);
		Assert.Equal("abcdef", _sink.Transcript.ReadText);
		Assert.Equal(2, _sink.Transcript.Entries.Count(static entry => entry.Direction == TranscriptDirection.Read));
	}

	/// <summary>
	/// Verifies that a failure of an operation is recorded as the sanitized description, once, with the fixed message of the exception and nothing of the device.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheDeviceStaysSilent_RecordsTheFailureOnce()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync();
		await using DeviceSession scope = session;
		transport.Responder = static write => write.StartsWith("show hang", StringComparison.Ordinal) ? [] : null;

		// Act
		NetTillerException failure = await Assert.ThrowsAnyAsync<NetTillerException>(() => session.SendCommandAsync("show hang", new CommandOptions { ReadTimeout = TimeSpan.FromSeconds(1) }, Ct));

		// Assert
		TranscriptEntry error = Assert.Single(_sink.Transcript.Entries, static entry => entry.Direction == TranscriptDirection.Error);
		Assert.StartsWith(failure.GetType().Name + " [", error.Text, StringComparison.Ordinal);
		Assert.DoesNotContain("show hang", error.Text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a login that fails is recorded, the transcript is closed, and the transport is released.
	/// </summary>
	[Fact]
	public async Task CreateAsync_WhenThePreparationFails_RecordsTheFailureAndClosesTheTranscript()
	{
		// Arrange
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, string.Empty);
		transport.Close();
		DeviceConnectionOptions options = TestSessions.Options("cisco_ios", _time, transcriptSink: _sink);

		// Act
		_ = await Assert.ThrowsAsync<IOException>(() => TestSessions.OpenAsync(transport, options));

		// Assert
		Assert.Contains(_sink.Transcript.Entries, static entry => entry.Direction == TranscriptDirection.Error);
		Assert.Equal(TranscriptDirection.Close, _sink.Transcript.Entries[^1].Direction);
		Assert.Equal(1, _sink.Transcript.Disposals);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that a sink that cannot open the transcript fails the session with the fixed message and releases the transport.
	/// </summary>
	[Fact]
	public async Task CreateAsync_WhenTheSinkCannotOpen_FailsWithTheFixedMessageAndClosesTheTransport()
	{
		// Arrange
		_sink.OpenFailure = new IOException("no space left on /var/log");
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, string.Empty);
		DeviceConnectionOptions options = TestSessions.Options("generic", _time, transcriptSink: _sink);

		// Act
		NetTillerException error = await Assert.ThrowsAsync<NetTillerException>(() => TestSessions.OpenAsync(transport, options));

		// Assert
		Assert.Equal(SessionTranscriptRecorder.FAILURE_MESSAGE, error.Message);
		Assert.True(transport.Disposed);
		Assert.Empty(transport.Writes);
	}

	/// <summary>
	/// Verifies that a sink and a log writer together are refused and that the transport is closed.
	/// </summary>
	[Fact]
	public async Task CreateAsync_WithASinkAndATranscriptWriter_IsRefusedAndClosesTheTransport()
	{
		// Arrange
		using StringWriter log = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, string.Empty);
		DeviceConnectionOptions options = TestSessions.Options("generic", _time, transcriptWriter: log, transcriptSink: _sink);

		// Act
		ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(() => TestSessions.OpenAsync(transport, options));

		// Assert
		Assert.Equal("options", error.ParamName);
		Assert.True(transport.Disposed);
		Assert.Empty(_sink.Opened);
	}

	/// <summary>
	/// Verifies that a transcript that cannot be kept in the middle of a session fails the operation with the fixed message and ends the shell state: the session is not trusted any more.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheTranscriptFails_FailsTheOperationAndPoisonsTheSession()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.ShowOutputs["show version"] = ["IOS 15.2"];
		_sink.Transcript.FailAppend = static _ => new IOException("no space left on /var/log");

		// Act
		NetTillerException error = await Assert.ThrowsAsync<NetTillerException>(() => session.SendCommandAsync("show version", null, Ct));

		// Assert
		Assert.Equal(SessionTranscriptRecorder.FAILURE_MESSAGE, error.Message);
		Assert.False(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that closing a session whose transcript does not close returns after the close timeout instead of holding the caller.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheTranscriptNeverCloses_ReturnsAfterTheCloseTimeout()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("cisco_ios", _time, transcriptSink: _sink, sessionCloseTimeout: TimeSpan.FromSeconds(3)));
		TaskCompletionSource hang = new(TaskCreationOptions.RunContinuationsAsynchronously);
		_sink.Transcript.DisposeGate = hang.Task;

		// Act
		Task close = session.DisposeAsync().AsTask();
		await _time.AdvanceUntilCompletedAsync(close, TimeSpan.FromSeconds(1));
		hang.SetResult();

		// Assert
		Assert.True(close.IsCompletedSuccessfully);
		Assert.True(_time.Elapsed >= TimeSpan.FromSeconds(3));
	}
}
