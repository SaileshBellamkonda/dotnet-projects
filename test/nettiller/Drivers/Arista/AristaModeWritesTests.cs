// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Arista;

/// <summary>
/// Tests of what the <c>arista_eos</c> driver writes for the setup of a session, the prompt search, the enable exchange, the configuration mode and the save, read through the public surface of the session only: the writes to the device, what the commands return, and the state of the
/// scripted device.
/// </summary>
/// <remarks>
/// The scenarios are the ones that the test project of the core plays with the driver, the base prompt, the mode checks and the privileged and save entry points of the session added to the assertions. Those entry points are internal to the core, so this class asserts the writes
/// and the effect on the device instead, and the package is covered by its own tests; the enable exchange has no public entry point on the session, so its tests are in the test project of the core, and the save is reached through <c>SendConfigAsync</c>.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AristaModeWritesTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies the exact writes of Arista session setup: Enter, terminal width, paging, then prompt detection, and that the first command after the open returns the prompt of the host without the output.
	/// </summary>
	[Fact]
	public async Task OpenAsync_Arista_WritesTheSetupSequenceAndTheNextCommandReturnsThePrompt()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		device.ShowOutputs["show clock"] = ["Mon Jan  1 12:00:00 2024"];
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);
		CommandResult result = await session.SendCommandAsync("show clock", null, Ct);

		// Assert
		Assert.Equal(["\n", "terminal length 0\n", "terminal width 511\n", "\n"], transport.Writes.Take(4));
		Assert.Equal("show clock\n", transport.Writes[^1]);
		Assert.Equal("Mon Jan  1 12:00:00 2024", result.Output);
		Assert.Equal("arista1#", result.Prompt);
	}

	/// <summary>
	/// Verifies that a long host name is kept whole as the base prompt: the prompt that a command returns holds the whole name.
	/// </summary>
	[Fact]
	public async Task OpenAsync_AristaWithLongHostname_KeepsTheFullPrompt()
	{
		// Arrange
		EosScript device = new("loc1-core01-very-long-name", startPrivileged: true);
		device.ShowOutputs["show clock"] = ["Mon Jan  1 12:00:00 2024"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);

		// Act
		CommandResult result = await session.SendCommandAsync("show clock", null, Ct);

		// Assert
		Assert.Equal("loc1-core01-very-long-name#", result.Prompt);
		Assert.Equal("Mon Jan  1 12:00:00 2024", result.Output);
	}

	/// <summary>
	/// Verifies that user mode (prompt ending in <c>&gt;</c>) is accepted during preparation: the session is open, it is not in the privileged mode, and a command returns the prompt with the angle bracket.
	/// </summary>
	[Fact]
	public async Task OpenAsync_AristaInUserMode_OpensAndIsNotEnabled()
	{
		// Arrange
		EosScript device = new("leaf01");
		device.ShowOutputs["show clock"] = ["Mon Jan  1 12:00:00 2024"];
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);
		bool enabled = await session.IsEnabledAsync(Ct);
		CommandResult result = await session.SendCommandAsync("show clock", null, Ct);

		// Assert
		Assert.False(enabled);
		Assert.Equal("leaf01>", result.Prompt);
	}

	/// <summary>
	/// Verifies that a device that prints nothing for <c>terminal width</c> still opens: the wait ends after ten seconds and the paging command follows.
	/// </summary>
	[Fact]
	public async Task OpenAsync_AristaWhenTerminalWidthIsSilent_ContinuesWithPaging()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true) { SilentTerminalWidth = true };
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);

		// Assert
		Assert.Equal(["\n", "terminal length 0\n", "terminal width 511\n", "\n"], transport.Writes);
		Assert.True(await session.IsEnabledAsync(Ct));
	}

	/// <summary>
	/// Verifies that a configuration send in the privileged mode writes no enable: the mode is known from the prompt, so the send goes straight to the configuration mode.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenAlreadyPrivileged_WritesNoEnable()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.SendConfigAsync(["vlan 100"], null, Ct);

		// Assert
		Assert.DoesNotContain("enable\n", transport.Writes);
		Assert.Equal("configure terminal\n", transport.Writes.Skip(writesAfterOpen).First(static write => write != "\n"));
	}

	/// <summary>
	/// Verifies the configuration-mode round trip and the exact commands sent, judged by the state of the device: <c>configure terminal</c> enters, <c>end</c> leaves.
	/// </summary>
	[Fact]
	public async Task EnterAndExitConfigModeAsync_RoundTrip_UsesConfigureTerminalAndEnd()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.EnterConfigModeAsync(null, Ct);
		bool inConfig = device.InConfig;
		await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.True(inConfig);
		Assert.False(device.InConfig);
		Assert.Equal(["configure terminal\n"], transport.Writes.Skip(writesAfterOpen).Where(static write => write != "\n").Take(1));
		Assert.Contains("end\n", transport.Writes);
		Assert.Equal("end\n", transport.Writes.Where(static write => write != "\n").Last());
	}

	/// <summary>
	/// Verifies that entering configuration mode on a host with a long name ends at the configuration prompt, which holds the whole host name.
	/// </summary>
	[Fact]
	public async Task EnterConfigModeAsync_WithLongHostname_ReadsThroughToTheConfigPrompt()
	{
		// Arrange
		EosScript device = new("loc1-core01-very-long-name", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);

		// Act
		string output = await session.EnterConfigModeAsync(null, Ct);

		// Assert
		Assert.True(device.InConfig);
		Assert.EndsWith("loc1-core01-very-long-name(config)#", output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies a configuration session: entering it prints <c>(config-s-name)#</c>, and leaving it keeps it pending, which prints <c>host(name)#</c> that must not be mistaken for configuration mode, so the next command is read to that prompt.
	/// </summary>
	/// <param name="sessionName">The name of the session.</param>
	[Theory]
	[InlineData("s1")]
	[InlineData("s2")]
	public async Task ConfigSession_WhenLeftWithAPendingSession_ShowsThePendingPromptOutsideTheConfigMode(string sessionName)
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		device.ShowOutputs["show clock"] = ["Mon Jan  1 12:00:00 2024"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.EnterConfigModeAsync("configure session " + sessionName, Ct);
		bool inSession = device.InConfig;
		await session.ExitConfigModeAsync(Ct);
		CommandResult result = await session.SendCommandAsync("show clock", null, Ct);

		// Assert
		Assert.True(inSession);
		Assert.False(device.InConfig);
		Assert.Equal(sessionName, device.PendingSession);
		Assert.Equal($"arista1({sessionName})#", device.Prompt);
		Assert.Equal($"arista1({sessionName})#", result.Prompt);
		Assert.Equal(["configure session " + sessionName + "\n"], transport.Writes.Skip(writesAfterOpen).Where(static write => write != "\n").Take(1));
	}

	/// <summary>
	/// Verifies that a pending configuration session does not stop a later configuration mode entry.
	/// </summary>
	[Fact]
	public async Task EnterConfigModeAsync_WithPendingSessionPrompt_EntersConfigMode()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);
		await session.EnterConfigModeAsync("configure session s1", Ct);
		await session.ExitConfigModeAsync(Ct);

		// Act
		await session.EnterConfigModeAsync(null, Ct);

		// Assert
		Assert.True(device.InConfig);
	}

	/// <summary>
	/// Verifies that a configuration send with the save after it saves once, after leaving the configuration mode, with the family command <c>copy running-config startup-config</c>, and that the result says so.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithSaveAfter_SavesOnceAfterLeavingConfigMode()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);

		// Act
		ConfigResult result = await session.SendConfigAsync(["vlan 100"], new ConfigOptions { SaveAfter = true }, Ct);

		// Assert
		string[] commands = [.. transport.Writes.Where(static write => write != "\n")];
		Assert.Equal(["terminal length 0\n", "terminal width 511\n", "configure terminal\n", "vlan 100\n", "end\n", "copy running-config startup-config\n"], commands);
		Assert.True(result.Saved);
		Assert.Equal(1, device.SaveCount);
		Assert.False(device.InConfig);
	}

}
