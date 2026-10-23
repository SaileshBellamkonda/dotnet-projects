// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="DeviceConfigException.LineIndex"/> and <see cref="DeviceConfigException.RetainedLineCount"/> as <see cref="DeviceSession.SendConfigAsync"/> sets them: a
/// rejected line carries its position and, by default, the lines that came before it as retained; a refused commit or save, and a refused configuration retrieval, carry neither.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceSessionRejectedLineTests
{
	private const string ERROR_PATTERN = "% Invalid input.*$";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that a rejected line carries its zero-based position and that the lines before it are counted as retained, on both read paths of the engine (with and without
	/// echo verification), and when the caller asked to stay in configuration mode.
	/// </summary>
	/// <param name="verifyEcho">Whether each command echo is verified.</param>
	/// <param name="exitConfigMode">Whether the session leaves configuration mode after the error.</param>
	[Theory]
	[InlineData(true, true)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	public async Task SendConfigAsync_WhenALineIsRejected_CarriesItsPositionAndCountsTheEarlierLinesAsRetained(bool verifyEcho, bool exitConfigMode)
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		device.RejectedConfig.Add("bogus command");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(
				["hostname ok", "interface Gi0/1", "bogus command", "never sent"],
				new ConfigOptions { ErrorPattern = ERROR_PATTERN, VerifyCommandEcho = verifyEcho, ExitConfigMode = exitConfigMode },
				Ct));

		// Assert
		Assert.Equal(2, exception.LineIndex);
		Assert.Equal(2, exception.RetainedLineCount);
		Assert.Equal("bogus command", exception.Command);
		Assert.Equal(3, session.ConfigLinesSent);
	}

	/// <summary>
	/// Verifies that the first line can be the rejected one: nothing was accepted before it, so nothing is retained.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheFirstLineIsRejected_RetainsNothing()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		device.RejectedConfig.Add("bogus command");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["bogus command", "hostname ok"], new ConfigOptions { ErrorPattern = ERROR_PATTERN }, Ct));

		// Assert
		Assert.Equal(0, exception.LineIndex);
		Assert.Equal(0, exception.RetainedLineCount);
	}

	/// <summary>
	/// Verifies that a configuration retrieval that reads as a rejection carries no line index either.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WhenTheReplyReadsAsARejection_CarriesNoLineIndex()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: false);
		device.ShowOutputs["show running-config"] = ["            ^", "% Invalid input detected at '^' marker."];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.GetConfigAsync(ConfigSource.Running, Ct));

		// Assert
		Assert.Null(exception.LineIndex);
		Assert.Null(exception.RetainedLineCount);
	}

	/// <summary>
	/// Verifies that a commit the device refuses is not a rejected line: the exception has no line index and no retained count, so a caller cannot mistake it for one.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheCommitIsRefused_CarriesNoLineIndex()
	{
		// Arrange
		JunosScript device = new() { FailCommits = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["set system ntp server 10.0.0.1"], new ConfigOptions { CommitAfter = true, AutomaticRollback = false }, Ct));

		// Assert
		Assert.Null(exception.LineIndex);
		Assert.Null(exception.RetainedLineCount);
		Assert.Equal("The commit failed; the device did not report success.", exception.Message);
	}

	/// <summary>
	/// Verifies that code that builds the exception itself can set both values and read them back, and that they default to <see langword="null"/>.
	/// </summary>
	[Fact]
	public void DeviceConfigException_WhenBuiltByACaller_CarriesTheValuesItSets()
	{
		// Act
		DeviceConfigException plain = new("failed");
		DeviceConfigException set = new("failed") { LineIndex = 4, RetainedLineCount = 2 };

		// Assert
		Assert.Null(plain.LineIndex);
		Assert.Null(plain.RetainedLineCount);
		Assert.Equal(4, set.LineIndex);
		Assert.Equal(2, set.RetainedLineCount);
	}
}
