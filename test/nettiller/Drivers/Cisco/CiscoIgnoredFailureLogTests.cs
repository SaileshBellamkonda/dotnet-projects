// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the one message that the Cisco ASA driver logs, through the real path that writes it: the firewall refuses the configuration mode while the driver widens the console, the driver ignores the failure and the session opens all the same, and the entry names the
/// device type and the type of the failure and nothing that the firewall or the caller supplied.
/// </summary>
/// <remarks>
/// The scripted device is an ASA that answers every command; with <c>RefuseConfigMode</c> it refuses <c>configure terminal</c> with an error text, as a context without configuration rights does. The logger records the level, the event id, the event name, the rendered text and the structured values of every entry of the session, so the tests can show both what was written and what was not. The message carried the id 2005 of NetTiller.Core before the driver moved into this package; the tests show that the id of the package is the only one written.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoIgnoredFailureLogTests
{
	private const int IGNORED_FAILURE = 14200;

	// The id that the same message had in NetTiller.Core, which keeps it for its own callers: no emission of the driver may carry it any more.
	private const int CORE_IGNORED_FAILURE = 2005;

	private const string CONFIGURE_TERMINAL = "configure terminal\n";

	private readonly ManualTimeProvider _time = new();

	/// <summary>
	/// Verifies that a firewall that refuses the configuration mode is written once, at the Debug level, with the id and name of the event of the package, the device type and the name of the type of the failure: the text is the fixed template, the entry carries no
	/// exception, the session opens and the width command is not sent.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task OpenAsync_WhenTheFirewallRefusesConfigurationMode_WritesOneDebugEntryOfTheIgnoredFailureAndOpens()
	{
		// Arrange
		RecordingLogger logger = new();
		AsaScript device = new() { RefuseConfigMode = true };
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("cisco_asa", _time, logger: logger));

		// Assert
		LoggedEvent entry = Assert.Single(logger.Events, static logged => logged.EventId == IGNORED_FAILURE);
		Assert.Equal(LogLevel.Debug, entry.Level);
		Assert.Equal("IgnoredFailure", entry.EventName);
		Assert.Equal("A best-effort operation failed and was ignored. DeviceType=cisco_asa, Error=DeviceModeException.", entry.Message);
		Assert.Null(entry.Exception);
		Assert.Equal("cisco_asa", entry.State["DeviceType"]);
		Assert.Equal("DeviceModeException", entry.State["ExceptionType"]);
		Assert.Equal(["DeviceType", "ExceptionType", "{OriginalFormat}"], entry.State.Keys.Order(StringComparer.Ordinal));
		Assert.Contains(CONFIGURE_TERMINAL, transport.Writes);
		Assert.DoesNotContain("terminal width 511\n", transport.Writes);
		Assert.Equal(0, session.ConfigLinesSent);
	}

	/// <summary>
	/// Verifies that the wire id of the emission is the one of the package and not the one of NetTiller.Core: the message that the driver writes carries 14200 and no entry of the open carries 2005, the id that the core keeps for the same text.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task OpenAsync_WhenTheFirewallRefusesConfigurationMode_WritesNoEntryUnderTheIdOfTheCore()
	{
		// Arrange
		RecordingLogger logger = new();
		AsaScript device = new() { RefuseConfigMode = true };
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("cisco_asa", _time, logger: logger));

		// Assert
		Assert.Contains(logger.Events, static logged => logged.EventId == IGNORED_FAILURE);
		Assert.DoesNotContain(logger.Events, static logged => logged.EventId == CORE_IGNORED_FAILURE);
		Assert.Equal(1, logger.Events.Count(static logged => logged.EventName == "IgnoredFailure"));
	}

	/// <summary>
	/// Verifies that nothing of the failure that was ignored reaches any log of the session: neither the host of the connection, nor the command that failed, nor the prompt of the firewall, nor the user name, the password or the enable secret.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task OpenAsync_WhenTheFirewallRefusesConfigurationMode_LogsNeitherTheHostNorTheCommandNorThePromptNorACredential()
	{
		// Arrange
		RecordingLogger logger = new();
		AsaScript device = new() { RefuseConfigMode = true };
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("cisco_asa", _time, logger: logger));

		// Assert
		string everything = logger.AllText;
		Assert.Contains(logger.Events, static logged => logged.EventId == IGNORED_FAILURE);
		Assert.DoesNotContain("device.example.com", everything, StringComparison.Ordinal);
		Assert.DoesNotContain("configure terminal", everything, StringComparison.Ordinal);
		Assert.DoesNotContain("ciscoasa", everything, StringComparison.Ordinal);
		Assert.DoesNotContain("netops", everything, StringComparison.Ordinal);
		Assert.DoesNotContain(TestSessions.PASSWORD, everything, StringComparison.Ordinal);
		Assert.DoesNotContain(TestSessions.SECRET, everything, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a firewall that accepts the configuration mode writes no entry of the event: the message is written for the failure that was ignored and never for the width step itself.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task OpenAsync_WhenTheFirewallAcceptsConfigurationMode_WritesNoEntryOfTheIgnoredFailure()
	{
		// Arrange
		RecordingLogger logger = new();
		AsaScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("cisco_asa", _time, logger: logger));

		// Assert
		Assert.DoesNotContain(logger.Events, static logged => logged.EventId == IGNORED_FAILURE);
		Assert.Contains("terminal width 511\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that a firewall that rejects the width command with an error text writes no entry of the event either: the rejection of the width is not the failure that the driver ignores, only the refusal of the configuration mode is.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task OpenAsync_WhenTheFirewallRejectsOnlyTheWidthCommand_WritesNoEntryOfTheIgnoredFailure()
	{
		// Arrange
		RecordingLogger logger = new();
		AsaScript device = new() { RejectTerminalWidth = true };
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("cisco_asa", _time, logger: logger));

		// Assert
		Assert.DoesNotContain(logger.Events, static logged => logged.EventId == IGNORED_FAILURE);
		Assert.Contains("terminal width 511\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that a logger that throws changes nothing of what the preparation does: the firewall refuses the configuration mode, the driver ignores that and tries to write the message, the logger throws (from the write alone, or from the check of the level as well,
	/// from the moment the refused command is sent, for the one call that writes the message), and the session opens, writes what it writes with a working logger, logs out and disposes the transport on the close, and throws nothing.
	/// </summary>
	/// <param name="throwFromIsEnabled">Whether the logger throws from the check of the level as well as from the write.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task OpenAsync_WhenTheFirewallRefusesConfigurationModeAndTheLoggerThrows_OpensWithTheSameWritesAndThrowsNothing(bool throwFromIsEnabled)
	{
		// Arrange
		RecordingLogger recorder = new();
		AsaScript baselineDevice = new() { RefuseConfigMode = true };
		ScriptedDeviceTransport baselineTransport = baselineDevice.Attach(_time);
		DeviceSession baseline = await TestSessions.OpenAsync(baselineTransport, TestSessions.Options("cisco_asa", _time, logger: recorder));
		await baseline.DisposeAsync();
		ThrowingLogger logger = new(static () => new InvalidOperationException("The logger is broken."), throwFromIsEnabled);
		AsaScript device = new() { RefuseConfigMode = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		Func<string, IReadOnlyList<ScriptChunk>?> inner = transport.Responder!;
		transport.Responder = write =>
		{
			if (write == CONFIGURE_TERMINAL)
			{
				logger.Arm(1);
			}

			return inner(write);
		};

		// Act
		DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("cisco_asa", _time, logger: logger));
		Exception? failure = await Record.ExceptionAsync(() => session.DisposeAsync().AsTask());

		// Assert
		Assert.Null(failure);
		Assert.True(logger.Faults > 0);
		Assert.Equal(1, recorder.Events.Count(static logged => logged.EventId == IGNORED_FAILURE));
		Assert.Equal(baselineTransport.Writes, transport.Writes);
		Assert.Contains(CONFIGURE_TERMINAL, transport.Writes);
		Assert.DoesNotContain("terminal width 511\n", transport.Writes);
		Assert.True(device.LoggedOut);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies the one fault that the driver never swallows is not swallowed: when the logger throws <see cref="OutOfMemoryException"/> while the failure of the configuration mode is written, the exception leaves the open as it is, because a process that ran out of
	/// memory has nothing to continue with.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	[SuppressMessage("Usage", "CA2201:Do not raise reserved exception types", Justification = "The test plays the logger of a process that ran out of memory, which is the one fault the driver must not swallow.")]
	public async Task OpenAsync_WhenTheFirewallRefusesConfigurationModeAndTheLoggerThrowsOutOfMemory_TheExceptionEscapes()
	{
		// Arrange
		ThrowingLogger logger = new(static () => new OutOfMemoryException(), throwFromIsEnabled: false);
		AsaScript device = new() { RefuseConfigMode = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		Func<string, IReadOnlyList<ScriptChunk>?> inner = transport.Responder!;
		transport.Responder = write =>
		{
			if (write == CONFIGURE_TERMINAL)
			{
				logger.Arm(1);
			}

			return inner(write);
		};

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync(transport, TestSessions.Options("cisco_asa", _time, logger: logger));

		// Assert
		_ = await Assert.ThrowsAsync<OutOfMemoryException>(() => open);
		Assert.True(logger.Faults > 0);
	}
}
