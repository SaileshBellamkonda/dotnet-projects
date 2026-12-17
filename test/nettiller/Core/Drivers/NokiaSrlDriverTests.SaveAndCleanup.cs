// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

public sealed partial class NokiaSrlDriverTests
{
	#region Save and retrieval

	/// <summary>
	/// Verifies that saving sends <c>save startup</c> from running mode, reads the device's confirmation, and does not change the mode.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_FromRunningMode_SendsSaveStartup()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string output = await session.SaveConfigAsync(cancellationToken: Ct);

		// Assert
		Assert.Equal(["\n", "save startup\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Contains("Saved current running configuration", output, StringComparison.Ordinal);
		Assert.Equal(1, device.SaveCount);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that the captured reply of <c>save startup</c> is accepted as it is.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WithTheCapturedReply_Succeeds()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		transport.On("save startup\n", NokiaSrlCaptures.SaveStartup);

		// Act
		string output = await session.SaveConfigAsync(cancellationToken: Ct);

		// Assert
		Assert.Contains("/etc/opt/srlinux/config.json", output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a save whose output lacks the device's confirmation raises a configuration exception that carries the device output but not in its message.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WhenTheDeviceDoesNotConfirm_ThrowsDeviceConfigException()
	{
		// Arrange
		NokiaSrlScript device = new() { FailSave = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SaveConfigAsync(cancellationToken: Ct));

		// Assert
		Assert.Equal("save startup", exception.Command);
		Assert.Contains("Failed to write", exception.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("Failed to write", exception.Message, StringComparison.Ordinal);
		Assert.Equal(0, device.SaveCount);
	}

	/// <summary>
	/// Verifies that commit and save requested together commit first, leave the candidate, and then save.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithCommitAfterAndSaveAfter_CommitsThenSaves()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);

		// Act
		ConfigResult result = await session.SendConfigAsync([LINE_ONE], new ConfigOptions { CommitAfter = true, SaveAfter = true }, Ct);

		// Assert
		List<string> writes = [.. transport.Writes];
		Assert.True(result.Committed);
		Assert.True(result.Saved);
		Assert.Equal([LINE_ONE], device.Running);
		Assert.Equal(1, device.SaveCount);
		Assert.False(device.InConfig);
		Assert.True(writes.IndexOf("commit stay\n") < writes.IndexOf("enter running\n"));
		Assert.True(writes.IndexOf("enter running\n") < writes.IndexOf("save startup\n"));
	}

	/// <summary>
	/// Verifies that only the running configuration can be retrieved, with <c>info from running /</c>, and that its leading comment line is not mistaken for an error.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithRunningAndStartup_SupportsOnlyRunning()
	{
		// Arrange
		NokiaSrlScript device = new();
		device.ShowOutputs["info from running /"] = [.. NokiaSrlCaptures.InfoRunningSecretShapes];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);

		// Act
		string running = await session.GetConfigAsync(ConfigSource.Running, Ct);
		Task<string> startup = session.GetConfigAsync(ConfigSource.Startup, Ct);

		// Assert
		Assert.Equal(string.Join('\n', NokiaSrlCaptures.InfoRunningSecretShapes), running);
		Assert.StartsWith("    !!! ACL rules", running, StringComparison.Ordinal);
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => startup);
	}

	/// <summary>
	/// Verifies that a parse error is refused as a configuration instead of being stored as one.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WhenTheDeviceReportsAParseError_ThrowsDeviceConfigException()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		transport.On("info from running /\n", NokiaSrlCaptures.SetParsingError.Replace("set / bogus-path foo", "info from running /", StringComparison.Ordinal));

		// Act & Assert
		await Assert.ThrowsAsync<DeviceConfigException>(() => session.GetConfigAsync(ConfigSource.Running, Ct));
	}

	#endregion

	#region Error pattern

	/// <summary>
	/// Verifies that the default error pattern matches the error texts captured from the device, and no success text.
	/// </summary>
	/// <param name="text">The line of device output.</param>
	/// <param name="matches">Whether the pattern matches it.</param>
	[Theory]
	[InlineData("Parsing error: Unknown token 'bogus-path'. Options are ['!!', '!!!', '#', '>']", true)]
	[InlineData("Parsing error: Unknown token 'frobnicate'. Options are ['!', '#', '..', '/']", true)]
	[InlineData("Error: Commit failed", true)]
	[InlineData("Error in /network-instance[name=default]/interface[name=ethernet-1/1.0]:", true)]
	[InlineData("  Parsing error: Unknown token 'x'", true)]
	[InlineData("All changes have been committed. Starting new transaction.", false)]
	[InlineData("Nothing to commit. Starting new transaction.", false)]
	[InlineData("All changes have been discarded. Starting new transaction.", false)]
	[InlineData("Candidate 'private-admin' is not empty", false)]
	[InlineData("    description \"Parsing error: shown in a description\"", false)]
	[InlineData("ethernet-1/1 is down, reason port-admin-disabled", false)]
	public void DefaultErrorPattern_WithCapturedText_MatchesOnlyErrors(string text, bool matches)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve("nokia_srl");

		// Act
		bool matched = Regex.IsMatch(text, driver.DefaultErrorPattern, RegexOptions.Multiline | RegexOptions.CultureInvariant);

		// Assert
		Assert.Equal(matches, matched);
	}

	#endregion

	#region Cleanup

	/// <summary>
	/// Verifies that disposing right after the open, whose last prompt still shows the running mode, logs out with <c>quit</c> at once: the mode is known, so no Enter
	/// asks for it first.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_InRunningMode_WritesQuitAtOnce()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["quit\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.True(device.LoggedOut);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that disposing in configuration mode with uncommitted changes discards them (<c>discard stay</c>), leaves the candidate, and logs out.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_InConfigModeWithUncommittedChanges_DiscardsThemAndLogsOut()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		await session.SendConfigAsync([LINE_ONE], null, Ct);
		int writesBeforeDispose = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["\n", "discard stay\n", "enter running\n", "quit\n"], transport.Writes.Skip(writesBeforeDispose));
		Assert.Empty(device.Candidate);
		Assert.Empty(device.Running);
		Assert.True(device.LoggedOut);
	}

	#endregion

	#region Template platform

	/// <summary>
	/// Verifies that the parser platform of every SR Linux device type is the device type without the transport suffix (no template exists, so parsing reports it).
	/// </summary>
	[Theory]
	[InlineData("nokia_srl", "nokia_srl")]
	public void GetTemplatePlatform_WithNokiaSrlDeviceType_ReturnsTheDeviceTypeWithoutTransportSuffix(string deviceType, string expected)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);

		// Act
		string platform = driver.GetTemplatePlatform(deviceType);

		// Assert
		Assert.Equal(expected, platform);
	}

	#endregion
}
