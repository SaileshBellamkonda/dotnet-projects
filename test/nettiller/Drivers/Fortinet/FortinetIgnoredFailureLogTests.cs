// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Drivers.Fortinet;

/// <summary>
/// Tests of the one message that the Fortinet driver logs, through the real path that writes it: the session is closed while the device does not answer the command that restores the console output mode, the driver ignores the failure, and the entry names the
/// device type and the type of the failure and nothing that the device or the caller supplied.
/// </summary>
/// <remarks>
/// The scripted device is a FortiOS device that answers every command but one. A read of the restore times out before the time the close has, so the failure is a timeout of the read and not a cancellation of the close. The logger records the level, the event id, the event name, the rendered text and the structured values of every entry of the session, so the tests can show both what was written and what was not.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FortinetIgnoredFailureLogTests
{
	private const int IGNORED_FAILURE = 14100;

	// A phrase of the message of the read timeout of the engine, which must never reach a log through the message of the driver: it says nothing the device did, but it is the text of the failure.
	private const string TIMEOUT_MESSAGE_PHRASE = "without any of the texts the read waited for turning up";

	private readonly ManualTimeProvider _time = new();

	/// <summary>
	/// Verifies that a restore of the console output mode that gets no answer at close is written once, at the Debug level, with the id and name of the event of the package, the device type and the name of the type of the failure: the text is the fixed template and
	/// the entry carries no exception.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheRestoreOfTheOutputModeGetsNoAnswer_WritesOneDebugEntryOfTheIgnoredFailure()
	{
		// Arrange
		RecordingLogger logger = new();
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("fortinet", _time, logger: logger, readTimeout: TimeSpan.FromSeconds(2), sessionCloseTimeout: TimeSpan.FromSeconds(30)));
		transport.On("set output more\n", string.Empty);

		// Act
		await session.DisposeAsync();

		// Assert
		LoggedEvent entry = Assert.Single(logger.Events, static logged => logged.EventId == IGNORED_FAILURE);
		Assert.Equal(LogLevel.Debug, entry.Level);
		Assert.Equal("IgnoredFailure", entry.EventName);
		Assert.Equal("A best-effort operation failed and was ignored. DeviceType=fortinet, Error=DeviceReadTimeoutException.", entry.Message);
		Assert.Null(entry.Exception);
		Assert.Equal("fortinet", entry.State["DeviceType"]);
		Assert.Equal("DeviceReadTimeoutException", entry.State["ExceptionType"]);
		Assert.Equal(["DeviceType", "ExceptionType", "{OriginalFormat}"], entry.State.Keys.Order(StringComparer.Ordinal));
		Assert.Equal("exit\n", transport.Writes[^1]);
	}

	/// <summary>
	/// Verifies that nothing of the failure that was ignored reaches any log of the session: neither the text of the failure, nor the host of the connection, nor the command that failed, nor the prompt of the device.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheRestoreOfTheOutputModeGetsNoAnswer_LogsNeitherTheFailureTextNorTheHostNorTheCommandNorThePrompt()
	{
		// Arrange
		RecordingLogger logger = new();
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("fortinet", _time, logger: logger, readTimeout: TimeSpan.FromSeconds(2), sessionCloseTimeout: TimeSpan.FromSeconds(30)));
		transport.On("set output more\n", string.Empty);

		// Act
		await session.DisposeAsync();

		// Assert
		string everything = logger.AllText;
		Assert.Contains(logger.Events, static logged => logged.EventId == IGNORED_FAILURE);
		Assert.DoesNotContain(TIMEOUT_MESSAGE_PHRASE, everything, StringComparison.Ordinal);
		Assert.DoesNotContain("device.example.com", everything, StringComparison.Ordinal);
		Assert.DoesNotContain("set output more", everything, StringComparison.Ordinal);
		Assert.DoesNotContain("FGT-01", everything, StringComparison.Ordinal);
		Assert.DoesNotContain(TestSessions.PASSWORD, everything, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a close that stops because the time it has ran out in the middle of the restore writes nothing of the message: a cancellation is not a failure that was ignored, so no entry of the event is written, while the logout still goes out.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheCloseRunsOutInTheRestore_WritesNoEntryOfTheIgnoredFailure()
	{
		// Arrange
		RecordingLogger logger = new();
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("fortinet", _time, logger: logger, sessionCloseTimeout: TimeSpan.FromSeconds(3)));
		Func<string, IReadOnlyList<ScriptChunk>?> inner = transport.Responder!;
		bool silent = false;
		transport.Responder = write =>
		{
			silent |= write.StartsWith("config system console", StringComparison.Ordinal);
			return silent ? [] : inner(write);
		};

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.DoesNotContain(logger.Events, static logged => logged.EventId == IGNORED_FAILURE);
		Assert.Equal("exit\n", transport.Writes[^1]);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that a restore that succeeds writes no entry of the event: the message is written for the failure that was ignored and never for the restore itself.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheRestoreSucceeds_WritesNoEntryOfTheIgnoredFailure()
	{
		// Arrange
		RecordingLogger logger = new();
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("fortinet", _time, logger: logger));

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.DoesNotContain(logger.Events, static logged => logged.EventId == IGNORED_FAILURE);
		Assert.Equal("more", device.OutputMode);
	}

	/// <summary>
	/// Verifies that a logger that throws changes nothing of what the close does: the restore of the output mode gets no answer, the driver ignores that and tries to write the message, the logger throws (from the write alone, or from the check of the level
	/// as well), and the close still writes the logout, disposes the transport and throws nothing.
	/// </summary>
	/// <param name="throwFromIsEnabled">Whether the logger throws from the check of the level as well as from the write.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task DisposeAsync_WhenTheRestoreGetsNoAnswerAndTheLoggerThrows_StillLogsOutAndThrowsNothing(bool throwFromIsEnabled)
	{
		// Arrange
		ThrowingLogger logger = new(static () => new InvalidOperationException("The logger is broken."), throwFromIsEnabled);
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("fortinet", _time, logger: logger, readTimeout: TimeSpan.FromSeconds(2), sessionCloseTimeout: TimeSpan.FromSeconds(30)));
		transport.On("set output more\n", string.Empty);
		logger.Arm();

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.DisposeAsync().AsTask());

		// Assert
		Assert.Null(failure);
		Assert.True(logger.Faults > 0);
		Assert.Equal("exit\n", transport.Writes[^1]);
		Assert.True(device.LoggedOut);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that the one fault that the driver never swallows is not swallowed: when the logger throws <see cref="OutOfMemoryException"/> while the failure of the restore is written, the exception leaves the close as it is, because a process that
	/// ran out of memory has nothing to continue with.
	/// </summary>
	[Fact]
	[SuppressMessage("Usage", "CA2201:Do not raise reserved exception types", Justification = "The test plays the logger of a process that ran out of memory, which is the one fault the driver must not swallow.")]
	public async Task DisposeAsync_WhenTheRestoreGetsNoAnswerAndTheLoggerThrowsOutOfMemory_TheExceptionEscapes()
	{
		// Arrange
		ThrowingLogger logger = new(static () => new OutOfMemoryException(), throwFromIsEnabled: false);
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("fortinet", _time, logger: logger, readTimeout: TimeSpan.FromSeconds(2), sessionCloseTimeout: TimeSpan.FromSeconds(30)));
		transport.On("set output more\n", string.Empty);
		logger.Arm();

		// Act
		_ = await Assert.ThrowsAsync<OutOfMemoryException>(() => session.DisposeAsync().AsTask());

		// Assert
		Assert.True(logger.Faults > 0);
	}
}
