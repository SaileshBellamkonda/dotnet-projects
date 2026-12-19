// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Scripted-transcript tests of the <c>generic</c> driver, the driver for terminal servers and for any device without a platform of its own.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TerminalServerDriverTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Session preparation

	/// <summary>
	/// Verifies that generic session preparation only sends the initial Enter key and leaves the base prompt empty.
	/// </summary>
	[Fact]
	public async Task OpenAsync_Generic_SendsOnlyTheInitialEnter()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("generic", transport, _time);

		// Assert
		Assert.Equal(["\n"], transport.Writes);
		Assert.Equal(string.Empty, session.BasePrompt);
		Assert.Equal("generic", session.DeviceType);
	}

	#endregion

	#region Raw channel use

	/// <summary>
	/// Verifies that raw writes and reads work without preparation, including reading the prompt the device printed.
	/// </summary>
	[Fact]
	public async Task WriteAndReadAsync_OnAGenericSession_ExchangeRawText()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("generic", transport, _time);
		await session.ClearBufferAsync(true, null, Ct);

		// Act
		await session.WriteAsync("show clock\n", Ct);
		string output = await session.ReadUntilPatternAsync("router#", null, RegexOptions.None, Ct);

		// Assert
		Assert.Equal("show clock\n12:00:00 UTC\nrouter#", output);
	}

	/// <summary>
	/// Verifies that sending a command on a generic session detects the prompt by quiet-period reading and, with an empty base prompt, strips the last line.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_OnAGenericSession_DetectsThePromptAndStripsTheLastLine()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("generic", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync("show clock", null, Ct);

		// Assert
		Assert.Equal("router#", result.Prompt);
		Assert.Equal("12:00:00 UTC", result.Output);
		Assert.Equal("show clock\n", transport.Writes[^1]);
		Assert.True(transport.Writes.Count - writesAfterOpen >= 2);
	}

	/// <summary>
	/// Verifies that the generic driver has no save or commit and no enable mode semantics beyond "always privileged".
	/// </summary>
	[Fact]
	public async Task SaveAndCommitAsync_OnAGenericSession_AreUnsupported()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("generic", transport, _time);

		// Act
		Task<string> save = session.SaveConfigAsync(cancellationToken: Ct);
		Task<string> commit = session.CommitAsync(null, Ct);

		// Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => save);
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => commit);
	}

	/// <summary>
	/// Verifies that the generic driver cannot display a configuration.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_OnAGenericSession_IsUnsupported()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("generic", transport, _time);

		// Act
		Task<string> get = session.GetConfigAsync(ConfigSource.Running, Ct);

		// Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => get);
	}

	/// <summary>
	/// Verifies that the generic driver has no configuration mode: the mode methods never touch the device.
	/// </summary>
	[Fact]
	public async Task ConfigModeMethods_OnAGenericSession_NeverTouchTheDevice()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("generic", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		bool inConfig = await session.IsInConfigModeAsync(Ct);
		string enterOutput = await session.EnterConfigModeAsync(null, Ct);
		string exitOutput = await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.True(inConfig);
		Assert.Equal(string.Empty, enterOutput);
		Assert.Equal(string.Empty, exitOutput);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that a configuration push on a generic session writes its lines as ordinary commands and returns: it neither probes for a configuration
	/// mode nor fails with a mode failure when it leaves (a check pattern that is empty matches every prompt, so the exit check would always say that the session is still in
	/// the configuration mode). The lines select the mode themselves.
	/// </summary>
	/// <param name="verifyEcho">Whether each command echo is verified.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SendConfigAsync_OnAGenericSession_WritesTheLinesAndDoesNotFailToLeaveConfigurationMode(bool verifyEcho)
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("generic", transport, _time);
		int writesAfterOpen = transport.Writes.Count;
		string[] lines = ["configure terminal", "hostname edge01", "end"];

		// Act
		// The scripted device prints no error text for these lines, so the explicit empty pattern is the opt-out the platform asks for.
		ConfigResult result = await session.SendConfigAsync(lines, new ConfigOptions { VerifyCommandEcho = verifyEcho, ErrorPattern = string.Empty }, Ct);

		// Assert
		Assert.Equal(lines.Select(static line => line + "\n"), transport.Writes.Skip(writesAfterOpen));
		Assert.Equal(["hostname edge01"], device.AppliedConfig);
		Assert.False(device.InConfig);
		Assert.False(result.Committed);
		Assert.False(result.Saved);
		Assert.Equal(3, session.ConfigLinesSent);
	}

	/// <summary>
	/// Verifies that error detection works on a generic session with quiet-period reads, and that the rejection is the failure that reaches the caller
	/// (there is no configuration mode to leave, so nothing else is attempted).
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnAGenericSessionWithAnErrorPattern_ThrowsForTheRejectedLine()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		device.RejectedConfig.Add("bogus command");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("generic", transport, _time);
		int writesAfterOpen = transport.Writes.Count;
		ConfigOptions options = new() { ErrorPattern = "% Invalid input.*$", VerifyCommandEcho = false };

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["configure terminal", "bogus command", "hostname never-sent"], options, Ct));

		// Assert
		Assert.Equal("bogus command", exception.Command);
		Assert.DoesNotContain("bogus command", exception.Message, StringComparison.Ordinal);
		Assert.Equal(["configure terminal\n", "bogus command\n"], transport.Writes.Skip(writesAfterOpen));
	}

	/// <summary>
	/// Verifies that a rejected line is still found with echo verification on. The base prompt of a generic session is empty, so the read that follows each
	/// echo ends at once and a rejection can surface one line late: the exception is the same, but the line it names may be the next one. Use
	/// <see cref="ConfigOptions.VerifyCommandEcho"/> off (quiet-period reads) for exact attribution on a generic session.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnAGenericSessionWithEchoVerification_StillDetectsTheRejection()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		device.RejectedConfig.Add("bogus command");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("generic", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["configure terminal", "bogus command", "hostname next", "hostname never-sent"], new ConfigOptions { ErrorPattern = "% Invalid input.*$" }, Ct));

		// Assert
		Assert.Contains("% Invalid input", exception.MatchedError, StringComparison.Ordinal);
		Assert.DoesNotContain("hostname never-sent\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that a push with a save is refused (the generic driver has no save command) and that the one-shot guard says so before connecting.
	/// </summary>
	[Fact]
	public void ThrowIfConfigWouldNotPersist_OnTheGenericDriverWithSaveAfter_IsUnsupported()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve("generic");

		// Act and Assert
		Assert.Throws<DeviceUnsupportedException>(() => driver.ThrowIfConfigWouldNotPersist("generic", ["hostname edge01"], new ConfigOptions { SaveAfter = true }));
	}

	/// <summary>
	/// Verifies that a session refuses a send with a save before it writes the first line: the generic driver has no save command, so the lines would have been applied and the send would then
	/// have failed on the save.
	/// </summary>
	/// <returns>A task that completes when the refusal was asserted.</returns>
	[Fact]
	public async Task SendConfigAsync_OnAGenericSessionWithSaveAfter_IsRefusedBeforeAnyLineIsWritten()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("generic", transport, _time);
		int writesBefore = transport.Writes.Count;

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["hostname edge01"], new ConfigOptions { SaveAfter = true }, Ct));

		// Assert
		Assert.Contains("no save command", failure.Message, StringComparison.Ordinal);
		Assert.Equal(writesBefore, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that disposing a generic session only closes the transport (no logout command exists).
	/// </summary>
	[Fact]
	public async Task DisposeAsync_OnAGenericSession_WritesNothing()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("generic", transport, _time);

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["\n"], transport.Writes);
		Assert.True(transport.Disposed);
	}

	#endregion
}
