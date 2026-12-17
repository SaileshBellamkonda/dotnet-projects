// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Fortinet;

public sealed partial class FortinetOpenPreparationTests
{
	#region Console output mode

	/// <summary>
	/// Verifies that the console mode is read, and switched, when the session keeps the carriage returns that the device prints (line-feed normalization is off): every row of the reply then ends in a carriage return, which the reading of the row removes before it
	/// compares the value in the console configuration.
	/// </summary>
	/// <param name="version">The release the device reports.</param>
	[Theory]
	[InlineData("v7.0.5")]
	[InlineData("v6.4.9")]
	public async Task OpenAsync_WhenTheSessionKeepsTheCarriageReturnsOfTheDevice_ReadsTheConsoleModeAndSwitchesIt(string version)
	{
		// Arrange
		FortinetScript device = new(version: version);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceConnectionOptions options = TestSessions.Options("fortinet", _time, normalizeLineEndings: false);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(transport, options);

		// Assert
		Assert.Equal("standard", device.OutputMode);
		Assert.Contains("config system console\n", transport.Writes);
		Assert.Contains("set output standard\n", transport.Writes);
	}

	/// <summary>
	/// Verifies the rows of the console configuration that name the mode: the row needs an indent of blanks or a tab, more padding may stand before the value and at the end, and the mode decides whether
	/// the open changes the device. A row that names the standard mode writes nothing after the read. The assertions read only what the driver wrote; the test project of the core plays rows of its own and also reads the restore flag of the driver that the session holds.
	/// </summary>
	/// <param name="modeRow">The row the device prints.</param>
	/// <param name="mode">The mode the row names.</param>
	[Theory]
	[InlineData("    set output more", "more")]
	[InlineData("\tset output more", "more")]
	[InlineData("\t\tset output more", "more")]
	[InlineData("  set output more   ", "more")]
	[InlineData("    set output \tmore", "more")]
	[InlineData("    set output more\t", "more")]
	[InlineData("    set output standard", "standard")]
	[InlineData("\tset output standard   ", "standard")]
	public async Task OpenAsync_WithAnAcceptedConsoleConfigurationRow_ChangesTheDeviceOnlyForMore(string modeRow, string mode)
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		Answer(transport, CONSOLE_CONFIG_READ, "config system console", modeRow, "end");

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		string[] commands = CommandsOf(transport);
		Assert.Equal(mode == "more", commands.Contains("config system console\n"));
		Assert.Equal(mode == "more", commands.Contains("set output standard\n"));
		Assert.Equal(CONSOLE_CONFIG_READ + "\n", commands[2]);
		if (mode == "standard")
		{
			Assert.Equal(3, commands.Length);
		}
	}

	/// <summary>
	/// Verifies that a configuration reply without a recognisable mode row fails the open as a failed mode change without an inner exception, writes nothing that changes the device and does not log out: no indent, two blanks between the words, another
	/// letter case, another word, an empty value, the keyed form of another command, no row at all, and a row whose indent or end is a no-break space, which is not a blank or a tab, so it is never trimmed away.
	/// </summary>
	/// <param name="modeRow">The row the device prints.</param>
	[Theory]
	[InlineData("    set output MORE")]
	[InlineData("    set output Standard")]
	[InlineData("    set output brief")]
	[InlineData("    set output ")]
	[InlineData("set output more")]
	[InlineData("    set  output more")]
	[InlineData("    output              : standard")]
	[InlineData("    set login enable")]
	[InlineData("")]
	[InlineData("\u00A0set output more")]
	[InlineData("    set output\u00A0more")]
	[InlineData("    set output more\u00A0")]
	public async Task OpenAsync_WithAnUnrecognisedConsoleConfigurationRow_ThrowsDeviceModeExceptionWithoutChangingTheDevice(string modeRow)
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		Answer(transport, CONSOLE_CONFIG_READ, "config system console", modeRow, "end");

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => open);
		AssertUnrecognisedModeFailure(exception);
		Assert.DoesNotContain("config system console\n", transport.Writes);
		Assert.DoesNotContain("exit\n", transport.Writes);
		Assert.True(transport.Disposed);
		Assert.Equal("more", device.OutputMode);
	}

	#endregion

	#region Unanswered end

	/// <summary>
	/// Verifies that the open fails as a failed mode change, wrapping the read timeout, when the <c>end</c> that leaves the global scope after the read gets no answer:
	/// nothing was changed, so the transport is disposed without a logout and without a restore.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheEndThatLeavesTheScopeAfterTheReadGetsNoAnswer_ThrowsDeviceModeExceptionWithTheReadTimeout()
	{
		// Arrange
		FortinetScript device = new(virtualDomains: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		IgnoreTheNthEnd(transport, 1);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => open);
		Assert.Equal(DeviceModeKind.Unknown, exception.Kind);
		Assert.Equal(NetTillerFailureKind.ModeChangeFailed, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, exception.DeviceStateImpact);
		Assert.IsType<DeviceReadTimeoutException>(exception.InnerException);
		Assert.DoesNotContain("config system console\n", transport.Writes);
		Assert.DoesNotContain("exit\n", transport.Writes);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that the open fails with the plain read timeout, without a wrapper, when the <c>end</c> that closes the console block gets no answer: the change was not
	/// applied, and the transport is disposed without a logout and without a restore.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheEndThatClosesTheConsoleBlockGetsNoAnswer_ThrowsDeviceReadTimeoutException()
	{
		// Arrange
		FortinetScript device = new(virtualDomains: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		IgnoreTheNthEnd(transport, 2);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => open);
		Assert.Equal(NetTillerFailureKind.ReadTimeout, exception.FailureKind);
		Assert.True(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, exception.DeviceStateImpact);
		Assert.Equal("end\n", transport.Writes[^1]);
		Assert.DoesNotContain("set output more\n", transport.Writes);
		Assert.DoesNotContain("exit\n", transport.Writes);
		Assert.True(transport.Disposed);
		Assert.Equal("more", device.OutputMode);
	}

	/// <summary>
	/// Verifies that the open fails as a failed mode change, wrapping the read timeout, when the <c>end</c> that leaves the global scope after the switch gets no answer,
	/// and that the recovery of the driver puts the console mode back and logs out before the exception leaves.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheEndThatLeavesTheScopeAfterTheSwitchGetsNoAnswer_ThrowsDeviceModeExceptionAfterRestoringTheMode()
	{
		// Arrange
		FortinetScript device = new(virtualDomains: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		IgnoreTheNthEnd(transport, 3);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => open);
		Assert.Equal(DeviceModeKind.Unknown, exception.Kind);
		Assert.Equal(NetTillerFailureKind.ModeChangeFailed, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.IsType<DeviceReadTimeoutException>(exception.InnerException);
		Assert.Equal("exit\n", transport.Writes[^1]);
		Assert.Contains("abort\n", transport.Writes);
		Assert.Equal("more", device.OutputMode);
		Assert.True(device.LoggedOut);
		Assert.True(transport.Disposed);
	}

	#endregion
}
