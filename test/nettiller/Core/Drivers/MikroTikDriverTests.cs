// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Scripted-transcript tests of the <c>mikrotik_routeros</c> driver (MikroTik RouterOS 7 over SSH), written against the captures of a real RouterOS 7.23.8 Cloud Hosted Router.
/// </summary>
/// <remarks>
/// <para>
/// The device is <see cref="MikroTikScript"/>, whose replies are the members of <see cref="MikroTikCaptures"/>, played back with their ESC sequences and line breaks; the replies of the sized login are those that were
/// captured the way NetTiller connects (a 1000 x 511 pty, the login name with <c>+ct512w1000h</c>, a password set). Its prompt is <c>[admin@CHR] &gt; </c>: the
/// identity is inside the brackets (it may hold a space) and changes the moment <c>/system identity set</c> runs, and every prompt is preceded by <c>ESC [ 9999 B</c>. RouterOS has no configuration mode, so a configuration line is a
/// command like any other and takes effect when Enter is pressed: nothing is committed, saved or discarded.
/// </para>
/// <para>
/// The failures of a command, the question a command leaves open when an argument is missing, the pager and Safe Mode are in <c>MikroTikErrorTests</c>, <c>MikroTikArgumentPromptTests</c> (both in the MikroTik package tests) and
/// <see cref="MikroTikPagerTests"/>; the registration and the description are in <see cref="MikroTikPlatformTests"/>.
/// </para>
/// <para>
/// Output is compared without the line breaks around it: where a test pins an exact value it is the field line alone (<c>  name: CHR</c>), and elsewhere the text is searched for the lines the capture holds. No output
/// ever holds an ESC character, a carriage return, the command that was typed or the prompt.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class MikroTikDriverTests
{
	private const string DEVICE_TYPE = "mikrotik_routeros";

	private const string BRIDGE_ADD = "/interface bridge add name=br-lab";

	private const string VLAN_ADD = "/interface vlan add name=vlan-lab vlan-id=10 interface=br-lab";

	private const string EOIP_ADD = "/interface eoip add name=eoip-lab remote-address=10.99.99.1 tunnel-id=7";

	private const string TERSE = "/interface print terse without-paging";

	private const string WHERE = "/interface print terse without-paging where name=";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private static string Trimmed(string output) => output.Trim('\r', '\n');

	private static void AssertClean(string output)
	{
		Assert.DoesNotContain('\u001b', output);
		Assert.DoesNotContain('\r', output);
		Assert.DoesNotContain("[admin@", output, StringComparison.Ordinal);
	}

	#region Session preparation

	/// <summary>
	/// Verifies that a session reaches the prompt without a setup command (RouterOS ignores the size of the terminal, and the login name carries the size), for both keys of the family, and that the device is never asked
	/// for something it does not have: <c>/system routerboard print</c> is an error on a virtual router.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("mikrotik_routeros")]
	public async Task OpenAsync_MikroTik_ReachesThePromptWithoutAnySetupCommand(string deviceType)
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time);

		// Assert
		Assert.Equal(DEVICE_TYPE, session.Driver.Platform.Name);
		Assert.StartsWith("[admin@CHR]", session.BasePrompt, StringComparison.Ordinal);
		Assert.NotEmpty(transport.Writes);
		Assert.All(transport.Writes, static write => Assert.True(string.IsNullOrWhiteSpace(write), "The open of a RouterOS session writes only Enter keys."));
		Assert.Empty(device.Applied);
		Assert.False(device.InSafeMode);
	}

	/// <summary>
	/// Verifies that the base prompt follows the user and the identity of the device, whatever they are: the prompt pattern names no host.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithOtherUserAndIdentity_UsesThemInTheBasePrompt()
	{
		// Arrange
		MikroTikScript device = new("edge-1", "netops");
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);
		CommandResult result = await session.SendCommandAsync("/system identity print", null, Ct);

		// Assert
		Assert.StartsWith("[netops@edge-1]", session.BasePrompt, StringComparison.Ordinal);
		Assert.Equal("name: edge-1", Trimmed(result.Output).Trim());
		Assert.Contains("[netops@edge-1]", result.Prompt, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an identity with white space in it does not hide the prompt: the prompt of a router named <c>my router</c> is <c>[admin@my router] &gt; </c> (as captured), and the reply to the print is the name
	/// with its space.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithAnIdentityThatHoldsSpaces_FindsThePrompt()
	{
		// Arrange
		MikroTikScript device = new("my router");
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);
		CommandResult result = await session.SendCommandAsync("/system identity print", null, Ct);

		// Assert
		Assert.StartsWith("[admin@my router]", session.BasePrompt, StringComparison.Ordinal);
		Assert.Equal("name: my router", Trimmed(result.Output).Trim());
		Assert.Contains("[admin@my router] >", result.Prompt, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies, as captured, that the prompt takes the identity the moment it is set to a name with a space (<c>/system identity set name="my router"</c>), that the next prompt of the session is found with the
	/// space in it, and that setting the name back restores the prompt. The quotes are the device's own syntax and do not belong to the name.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_IdentitySetToANameWithASpace_ChangesThePromptToTheNameWithItsSpace()
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);

		// Act
		CommandResult set = await session.SendCommandAsync("/system identity set name=\"my router\"", null, Ct);
		CommandResult read = await session.SendCommandAsync("/system identity print", null, Ct);
		CommandResult back = await session.SendCommandAsync("/system identity set name=CHR", null, Ct);

		// Assert
		Assert.Contains("[admin@my router]", set.Prompt, StringComparison.Ordinal);
		Assert.Equal("name: my router", Trimmed(read.Output).Trim());
		Assert.Contains("[admin@CHR]", back.Prompt, StringComparison.Ordinal);
		Assert.Equal("CHR", device.Identity);
		Assert.Equal(["/system identity set name=\"my router\"", "/system identity set name=CHR"], device.Applied);
	}

	/// <summary>
	/// Verifies that a login with the default terminal handling, where the device draws the prompt padded with spaces and then again, ends at the prompt and gives clean replies afterwards.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithTheDefaultTerminalLogin_FindsThePaddedPromptAndReadsCleanReplies()
	{
		// Arrange
		MikroTikScript device = new(terminal: MikroTikScript.TerminalStyle.Default);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);
		CommandResult result = await session.SendCommandAsync("/system identity print", null, Ct);

		// Assert
		Assert.StartsWith("[admin@CHR]", session.BasePrompt, StringComparison.Ordinal);
		Assert.Equal("name: CHR", Trimmed(result.Output).Trim());
		AssertClean(result.Output);
	}

	/// <summary>
	/// Verifies that closing the session releases the transport.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_AfterACommand_DisposesTheTransport()
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);
		_ = await session.SendCommandAsync("/system identity print", null, Ct);

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.True(transport.Disposed);
	}

	#endregion

	#region Commands

	/// <summary>
	/// Verifies that the reply to <c>/system identity print</c> is the field line alone: the name of the router, with the two leading spaces, and no echo, no ESC sequence, no carriage return and no prompt.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_SystemIdentityPrint_ReturnsTheFieldLineAlone()
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync("/system identity print", null, Ct);

		// Assert
		Assert.Equal("  name: CHR", Trimmed(result.Output));
		AssertClean(result.Output);
		Assert.Equal("/system identity print\r", Assert.Single(transport.Writes.Skip(writesAfterOpen), static write => !string.IsNullOrWhiteSpace(write)));
		Assert.Contains("[admin@CHR]", result.Prompt, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that <c>/system resource print</c> and <c>/system resource print without-paging</c> (accepted by the device, the same output) return the version line (<c>version: 7.23.8 (long-term)</c>) and the
	/// product line that detection reads, and nothing the terminal added.
	/// </summary>
	/// <param name="command">The command.</param>
	[Theory]
	[InlineData("/system resource print")]
	[InlineData("/system resource print without-paging")]
	public async Task SendCommandAsync_SystemResourcePrint_ReturnsTheVersionAndProductLines(string command)
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);

		// Act
		CommandResult result = await session.SendCommandAsync(command, null, Ct);

		// Assert
		Assert.Contains("version: 7.23.8 (long-term)", result.Output, StringComparison.Ordinal);
		Assert.Contains("platform: MikroTik", result.Output, StringComparison.Ordinal);
		Assert.Contains("architecture-name: x86_64", result.Output, StringComparison.Ordinal);
		AssertClean(result.Output);
	}

	/// <summary>
	/// Verifies, for commands captured from the device, that the reply holds the lines of the capture and that the terminal's own characters are gone.
	/// </summary>
	/// <param name="command">The command.</param>
	/// <param name="expected">A line of the capture that the output must hold.</param>
	[Theory]
	[InlineData("/system clock print", "date: 2026-10-31")]
	[InlineData("/system package print", "0 routeros  7.23.8   2026-10-08 09:46:16  19.8MiB")]
	[InlineData("/system license print", "level: free")]
	[InlineData("/ip address print without-paging", "0 D 10.0.2.15/24  10.0.2.0  ether1     main")]
	[InlineData("/ip route print terse without-paging", "DAd dst-address=0.0.0.0/0 routing-table=main gateway=10.0.2.2")]
	[InlineData("/ip arp print terse without-paging", "0 DC address=10.0.2.2 mac-address=52:55:0A:00:02:02 interface=ether1 published=no status=reachable vrf=main")]
	[InlineData("/user active print without-paging", "0 2026-10-31 06:21:52  admin  192.168.127.1  ssh")]
	[InlineData("/interface ethernet print without-paging", "0 R ether1  1500  52:54:00:12:34:56  enabled")]
	[InlineData("/ip route print detail", "DAd   dst-address=0.0.0.0/0 routing-table=main gateway=10.0.2.2 immediate-gw=10.0.2.2%ether1")]
	[InlineData("/ip firewall filter print", "Flags: X - DISABLED, I - INVALID; D - DYNAMIC")]
	[InlineData("/log print", "system,info router rebooted")]
	public async Task SendCommandAsync_CapturedCommand_ReturnsTheCapturedLinesAndNoTerminalCharacters(string command, string expected)
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);

		// Act
		CommandResult result = await session.SendCommandAsync(command, null, Ct);

		// Assert
		Assert.Contains(expected, result.Output, StringComparison.Ordinal);
		AssertClean(result.Output);
		Assert.DoesNotContain(command, result.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a command that prints nothing (no neighbours, no leases) returns an empty output, and that the next command is not mixed up with it.
	/// </summary>
	/// <param name="command">The command.</param>
	[Theory]
	[InlineData("/ip neighbor print detail without-paging")]
	[InlineData("/ip dhcp-server lease print without-paging")]
	public async Task SendCommandAsync_ACommandThatPrintsNothing_ReturnsAnEmptyOutput(string command)
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);

		// Act
		CommandResult empty = await session.SendCommandAsync(command, null, Ct);
		CommandResult next = await session.SendCommandAsync("/system identity print", null, Ct);

		// Assert
		Assert.Equal(string.Empty, Trimmed(empty.Output).Trim());
		Assert.Equal("name: CHR", Trimmed(next.Output).Trim());
	}

	/// <summary>
	/// Verifies that <c>/system routerboard print</c>, an error on the virtual router, is returned as text of the device and leaves the session usable: the driver never depends on it.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_RouterboardPrintOnTheVirtualRouter_ReturnsTheErrorTextAndKeepsTheSession()
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult failed = await session.SendCommandAsync("/system routerboard print", null, Ct);
		CommandResult next = await session.SendCommandAsync("/system identity print", null, Ct);

		// Assert
		Assert.Contains("bad command name routerboard (line 1 column 9)", failed.Output, StringComparison.Ordinal);
		Assert.Equal("name: CHR", Trimmed(next.Output).Trim());
		Assert.DoesNotContain(transport.Writes.Take(writesAfterOpen), static write => write.Contains("routerboard", StringComparison.Ordinal));
	}

	#endregion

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

	#region Configuration retrieval

	/// <summary>
	/// Verifies that the running configuration is read with <c>/export</c> alone (no <c>show-sensitive</c>), that the header lines and the sections come back as the device printed them, and that nothing else is sent.
	/// unverified: not captured at the sized login for a router with no change; the export of the fresh router was captured at 24 x 80 (the export of the lab router is below, from the sized login).
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_Running_ReturnsTheExportAndSendsOnlyExport()
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string running = await session.GetConfigAsync(ConfigSource.Running, Ct);

		// Assert
		string[] lines = [.. running.Split('\n').Select(static line => line.TrimEnd('\r'))];
		Assert.Equal("# 2026-10-31 06:25:31 by RouterOS 7.23.8", lines.First(static line => line.Length > 0));
		Assert.Contains("# system id = XXXXXXXXXXX", lines);
		Assert.Contains("/interface ethernet", lines);
		Assert.Contains("set [ find default-name=ether1 ] disable-running-check=no", lines);
		Assert.Contains("/ip dhcp-client", lines);
		Assert.Contains("add interface=ether1 name=client1", lines);
		AssertClean(running);
		Assert.Equal(["/export"], transport.Writes.Skip(writesAfterOpen).Where(static write => !string.IsNullOrWhiteSpace(write)).Select(static write => write.TrimEnd('\r')));
	}

	/// <summary>
	/// Verifies, at the sized login, that the export of a router with the lab interfaces lists them in the sections of the device (the bridge, the tunnel with its MAC address, the VLAN on the bridge) and keeps the header
	/// lines, and that only <c>/export</c> is sent.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_AfterTheLabInterfaces_ReturnsTheExportThatListsThem()
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);
		await session.SendConfigAsync([BRIDGE_ADD, VLAN_ADD, EOIP_ADD], null, Ct);
		int writesAfterConfig = transport.Writes.Count;

		// Act
		string running = await session.GetConfigAsync(ConfigSource.Running, Ct);

		// Assert
		string[] lines = [.. running.Split('\n').Select(static line => line.TrimEnd('\r'))];
		Assert.Equal("# 2026-10-31 08:35:01 by RouterOS 7.23.8", lines.First(static line => line.Length > 0));
		Assert.Contains("/interface bridge", lines);
		Assert.Contains("add name=br-lab", lines);
		Assert.Contains("/interface eoip", lines);
		Assert.Contains("add mac-address=FE:49:A5:FE:A4:B0 name=eoip-lab remote-address=10.99.99.1 tunnel-id=7", lines);
		Assert.Contains("/interface vlan", lines);
		Assert.Contains("add interface=br-lab name=vlan-lab vlan-id=10", lines);
		AssertClean(running);
		Assert.Equal(["/export"], transport.Writes.Skip(writesAfterConfig).Where(static write => !string.IsNullOrWhiteSpace(write)).Select(static write => write.TrimEnd('\r')));
	}

	/// <summary>
	/// Verifies that a log line the router prints into the session while <c>/export</c> runs is not part of the configuration, and that every line of the export stays, one that holds the words of a log line in a comment or a continuation included.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithLogLinesPrintedDuringTheExport_LeavesThemOutAndKeepsEveryExportLine()
	{
		// Arrange
		const string LOG = "\r\u001b[K18:57:49 echo: system,error,critical login failure for user guest from 192.0.2.1 via ssh\u001b[K\r\n";
		string[] export =
		[
			"# 2026-12-13 18:53:47 by RouterOS 7.24.8",
			"/interface ethernet",
			"set [ find default-name=ether1 ] disable-running-check=no",
			"/system script",
			"add comment=\"18:57:49 echo: system,error,critical kept\" name=a source=\"\\",
			"    18:57:49 echo: system,error,critical kept\"",
			"# 18:57:49 echo: system,error,critical kept",
		];
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);
		transport.On("/export\r", "/export\r\n" + LOG + export[0] + "\r\n" + LOG + LOG + string.Join("\r\n", export[1..]) + "\r\n" + LOG + device.Prompt);

		// Act
		string running = await session.GetConfigAsync(ConfigSource.Running, Ct);

		// Assert
		string[] lines = [.. running.Split('\n').Select(static line => line.Trim('\r')).Where(static line => line.Length > 0)];
		Assert.Equal(export, lines);
	}

	/// <summary>
	/// Verifies that the export is read the same at the default terminal, where <c>print</c> pages by row: a short <c>/export</c> does not page, and no key is sent to a pager that never showed.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_AtTheDefaultTerminal_ReturnsTheWholeExportWithoutPagerKeys()
	{
		// Arrange
		MikroTikScript device = new(terminal: MikroTikScript.TerminalStyle.Default);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string running = await session.GetConfigAsync(ConfigSource.Running, Ct);

		// Assert
		Assert.Contains("add interface=ether1 name=client1", running, StringComparison.Ordinal);
		AssertClean(running);
		Assert.DoesNotContain(transport.Writes.Skip(writesAfterOpen), static write => write.StartsWith('q'));
		Assert.False(device.AtPager);
	}

	/// <summary>
	/// Verifies that RouterOS has no startup configuration to read: only the running configuration can be retrieved.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_Startup_IsUnsupported()
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		Task<string> startup = session.GetConfigAsync(ConfigSource.Startup, Ct);

		// Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => startup);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that an error line in place of the export is refused as a configuration instead of being stored as one.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WhenTheDeviceRejectsTheCommand_ThrowsDeviceConfigException()
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);
		transport.On("/export\r", MikroTikCaptures.BadCommandName.Replace("/bogus", "/export", StringComparison.Ordinal));

		// Act & Assert
		await Assert.ThrowsAsync<DeviceConfigException>(() => session.GetConfigAsync(ConfigSource.Running, Ct));
	}

	#endregion
}
