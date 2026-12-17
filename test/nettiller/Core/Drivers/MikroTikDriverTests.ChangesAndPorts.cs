// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

public sealed partial class MikroTikDriverTests
{
	#region Changes apply at once

	/// <summary>
	/// Verifies that a change of the identity is in the prompt of the reply to the command that made it, that the next read sees the new name, and that nothing but the command was written: there is nothing to commit
	/// or save.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_IdentitySet_ChangesThePromptAtOnce()
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult set = await session.SendCommandAsync("/system identity set name=lab1", null, Ct);
		CommandResult read = await session.SendCommandAsync("/system identity print", null, Ct);

		// Assert
		Assert.Equal(string.Empty, Trimmed(set.Output).Trim());
		Assert.Contains("[admin@lab1]", set.Prompt, StringComparison.Ordinal);
		Assert.Equal("name: lab1", Trimmed(read.Output).Trim());
		Assert.Equal("lab1", device.Identity);
		Assert.Equal(["/system identity set name=lab1", "/system identity print"], transport.Writes.Skip(writesAfterOpen).Where(static write => !string.IsNullOrWhiteSpace(write)).Select(static write => write.TrimEnd('\r')));
	}

	/// <summary>
	/// Verifies that a line which changes the identity does not stop the send: its reply ends at the prompt that shows the new identity, the base prompt is found again, and the line after it is read to the prompt
	/// of the new identity (a stale base prompt would match neither, and the read would run into its timeout).
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_AfterALineThatChangesTheIdentity_ReadsTheNextReplyToThePromptOfTheNewIdentity()
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);
		string[] lines = ["/system identity set name=lab1", BRIDGE_ADD];

		// Act
		ConfigResult result = await session.SendConfigAsync(lines, null, Ct);

		// Assert
		Assert.Equal(lines, device.Applied);
		Assert.False(result.ErrorDetected);
		Assert.Contains(BRIDGE_ADD, result.Output, StringComparison.Ordinal);
		Assert.StartsWith("[admin@lab1]", session.BasePrompt, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that configuration lines are written in order, each as a command, with nothing else written between them or after them: no commit, no save, no mode command. The device holds the lines at once.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_Lines_AreWrittenInOrderAndNothingElse()
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);
		int writesAfterOpen = transport.Writes.Count;
		string[] lines = [BRIDGE_ADD, VLAN_ADD, EOIP_ADD];

		// Act
		ConfigResult result = await session.SendConfigAsync(lines, null, Ct);

		// Assert
		string[] sent = [.. transport.Writes.Skip(writesAfterOpen).Where(static write => !string.IsNullOrWhiteSpace(write)).Select(static write => write.TrimEnd('\r'))];
		Assert.Equal(lines, sent);
		Assert.Equal(lines, device.Applied);
		Assert.False(result.Committed);
		Assert.False(result.Saved);
		Assert.False(result.ErrorDetected);
	}

	/// <summary>
	/// Verifies that a request for a commit or for a save is refused before anything is sent, because RouterOS has neither: configuration takes effect as the lines are entered.
	/// </summary>
	/// <param name="commit">Whether the request asks for a commit.</param>
	/// <param name="save">Whether the request asks for a save.</param>
	[Theory]
	[InlineData(true, false)]
	[InlineData(false, true)]
	public async Task SendConfigAsync_WithCommitAfterOrSaveAfter_IsRefusedBeforeAnythingIsSent(bool commit, bool save)
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync([BRIDGE_ADD], new ConfigOptions { CommitAfter = commit, SaveAfter = save }, Ct));

		// Assert
		Assert.NotNull(refusal);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.Empty(device.Applied);
	}

	/// <summary>
	/// Verifies that the methods of the configuration mode and the enable mode never send a command: RouterOS has neither, the session is always where configuration can be typed, and there is nothing to discard.
	/// </summary>
	[Fact]
	public async Task ModeMethods_OnMikroTik_NeverSendACommand()
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		bool enabled = await session.IsEnabledAsync(Ct);
		string enableOutput = await session.EnableAsync(Ct);
		string enterOutput = await session.EnterConfigModeAsync(null, Ct);
		bool inConfig = await session.IsInConfigModeAsync(Ct);
		string exitOutput = await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.True(enabled);
		Assert.True(inConfig);
		Assert.Equal(string.Empty, enableOutput);
		Assert.Equal(string.Empty, enterOutput.Trim());
		Assert.Equal(string.Empty, exitOutput.Trim());
		Assert.All(transport.Writes.Skip(writesAfterOpen), static write => Assert.True(string.IsNullOrWhiteSpace(write), "A mode method of a platform without modes writes at most an Enter key."));
	}

	/// <summary>
	/// Verifies that a change reaches the device when the line is entered and is not undone when the session ends: nothing is staged, so ending the session without a commit loses nothing, and the next session
	/// finds the new identity in its first prompt.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_AfterAChange_LeavesTheChangeOnTheDevice()
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport first = device.Attach(_time);
		DeviceSession firstSession = await TestSessions.OpenAsync(DEVICE_TYPE, first, _time);
		_ = await firstSession.SendCommandAsync("/system identity set name=lab1", null, Ct);

		// Act
		await firstSession.DisposeAsync();
		ScriptedDeviceTransport second = device.Attach(_time);
		await using DeviceSession secondSession = await TestSessions.OpenAsync(DEVICE_TYPE, second, _time);
		CommandResult after = await secondSession.SendCommandAsync("/system identity print", null, Ct);

		// Assert
		Assert.Equal(["/system identity set name=lab1"], device.Applied);
		Assert.StartsWith("[admin@lab1]", secondSession.BasePrompt, StringComparison.Ordinal);
		Assert.Equal("name: lab1", Trimmed(after.Output).Trim());
	}

	#endregion

	#region Ports

	/// <summary>
	/// Verifies the terse interface list that the port reads use: one line per interface, the flags between the item number and the name (<c>R</c> running), and the names as the device prints them.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_InterfacePrintTerse_ReturnsOneLinePerInterfaceWithItsFlags()
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);

		// Act
		CommandResult result = await session.SendCommandAsync(TERSE, null, Ct);

		// Assert
		string[] lines = [.. result.Output.Split('\n').Select(static line => line.TrimEnd('\r')).Where(static line => line.Length > 0)];
		Assert.Equal(2, lines.Length);
		Assert.StartsWith("0 R name=ether1 default-name=ether1 type=ether", lines[0], StringComparison.Ordinal);
		Assert.StartsWith("1 R name=lo type=loopback", lines[1], StringComparison.Ordinal);
		AssertClean(result.Output);
	}

	/// <summary>
	/// Verifies the read of one interface, the form the port reads use (<c>/interface print terse without-paging where name=&lt;name&gt;</c>): one line for an interface the device has, whose flags column is as wide
	/// as its own flags (a running one is <c>4 R name=</c>, a disabled one <c>4 X name=</c> and a tunnel that does not run <c>2 name=</c>), the same interface after it was enabled again, and, for a name the device does not
	/// have, no line at all and no error: the device answers with the blank line and the prompt. The text is that of the captures; nothing of the device is invented.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_InterfacePrintTerseWhereName_ReturnsOneLineWithTheFlagsOfItsState()
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);
		await session.SendConfigAsync([BRIDGE_ADD, VLAN_ADD, EOIP_ADD], null, Ct);

		// Act
		CommandResult running = await session.SendCommandAsync(WHERE + "vlan-lab", null, Ct);
		CommandResult notRunning = await session.SendCommandAsync(WHERE + "eoip-lab", null, Ct);
		CommandResult physical = await session.SendCommandAsync(WHERE + "ether1", null, Ct);
		_ = await session.SendCommandAsync("/interface disable vlan-lab", null, Ct);
		CommandResult disabled = await session.SendCommandAsync(WHERE + "vlan-lab", null, Ct);
		_ = await session.SendCommandAsync("/interface enable vlan-lab", null, Ct);
		CommandResult enabledAgain = await session.SendCommandAsync(WHERE + "vlan-lab", null, Ct);
		CommandResult missing = await session.SendCommandAsync(WHERE + "nosuch", null, Ct);
		CommandResult next = await session.SendCommandAsync("/system identity print", null, Ct);

		// Assert
		Assert.StartsWith("4 R name=vlan-lab type=vlan mtu=1500 actual-mtu=1500", Trimmed(running.Output), StringComparison.Ordinal);
		Assert.StartsWith("2 name=eoip-lab type=eoip", Trimmed(notRunning.Output), StringComparison.Ordinal);
		Assert.StartsWith("0 R name=ether1 default-name=ether1 type=ether", Trimmed(physical.Output), StringComparison.Ordinal);
		Assert.StartsWith("4 X name=vlan-lab type=vlan mtu=1500 vrf=main", Trimmed(disabled.Output), StringComparison.Ordinal);
		Assert.Contains("last-link-down-time=", disabled.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("actual-mtu", disabled.Output, StringComparison.Ordinal);
		Assert.StartsWith("4 R name=vlan-lab type=vlan mtu=1500 actual-mtu=1500", Trimmed(enabledAgain.Output), StringComparison.Ordinal);
		Assert.Single(running.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
		Assert.Equal(string.Empty, Trimmed(missing.Output).Trim());
		Assert.Equal("name: CHR", Trimmed(next.Output).Trim());
		AssertClean(running.Output + notRunning.Output + disabled.Output + missing.Output);
	}

	/// <summary>
	/// Verifies the port states of the whole interface list, with the white space of the flags column kept: a running interface (<c>R</c>), a tunnel whose peer is unreachable (no flag), and the same list after the
	/// VLAN was disabled (<c>X</c>), where the disabled item widens the flags column of every line (the lists after the disable and the enable were captured at 24 x 80).
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_InterfacePrintTerse_KeepsTheFlagsColumnOfEachState()
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);
		await session.SendConfigAsync([BRIDGE_ADD, VLAN_ADD, EOIP_ADD], null, Ct);

		// Act
		CommandResult running = await session.SendCommandAsync(TERSE, null, Ct);
		_ = await session.SendCommandAsync("/interface disable vlan-lab", null, Ct);
		CommandResult disabled = await session.SendCommandAsync(TERSE, null, Ct);
		_ = await session.SendCommandAsync("/interface enable vlan-lab", null, Ct);
		CommandResult enabledAgain = await session.SendCommandAsync(TERSE, null, Ct);

		// Assert
		Assert.Contains("\n4 R name=vlan-lab type=vlan", "\n" + Trimmed(running.Output), StringComparison.Ordinal);
		Assert.Contains("\n2   name=eoip-lab type=eoip", "\n" + Trimmed(running.Output), StringComparison.Ordinal);
		Assert.Contains("\n4 X  name=vlan-lab type=vlan", "\n" + Trimmed(disabled.Output), StringComparison.Ordinal);
		Assert.Contains("\n0  R name=ether1 default-name=ether1", "\n" + Trimmed(disabled.Output), StringComparison.Ordinal);
		Assert.Contains("\n2    name=eoip-lab type=eoip", "\n" + Trimmed(disabled.Output), StringComparison.Ordinal);
		Assert.Contains("\n4 R name=vlan-lab type=vlan", "\n" + Trimmed(enabledAgain.Output), StringComparison.Ordinal);
		Assert.Equal(["/interface disable vlan-lab", "/interface enable vlan-lab"], device.Applied.Skip(3));
	}

	/// <summary>
	/// Verifies that an interface is disabled and enabled by name with <c>/interface disable &lt;name&gt;</c> and <c>/interface enable &lt;name&gt;</c> sent as configuration lines, without a mode, a commit or a save.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_DisableAndEnable_AreTheOnlyLinesWrittenForAPortBounce()
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);
		await session.SendConfigAsync([BRIDGE_ADD, VLAN_ADD, EOIP_ADD], null, Ct);
		int writesBefore = transport.Writes.Count;

		// Act
		ConfigResult down = await session.SendConfigAsync(["/interface disable vlan-lab"], null, Ct);
		ConfigResult up = await session.SendConfigAsync(["/interface enable vlan-lab"], null, Ct);

		// Assert
		string[] sent = [.. transport.Writes.Skip(writesBefore).Where(static write => !string.IsNullOrWhiteSpace(write)).Select(static write => write.TrimEnd('\r'))];
		Assert.Equal(["/interface disable vlan-lab", "/interface enable vlan-lab"], sent);
		Assert.False(down.Committed);
		Assert.False(up.Committed);
		Assert.False(down.ErrorDetected);
		Assert.False(up.ErrorDetected);
	}

	#endregion
}
