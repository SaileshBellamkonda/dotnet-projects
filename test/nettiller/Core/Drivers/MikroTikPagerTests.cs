// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the pager of RouterOS and of Safe Mode, the two things that change what the device shows after a command.
/// </summary>
/// <remarks>
/// <para>
/// RouterOS ignores the size of the pseudo terminal. At the default terminal handling <c>print</c> pages by row (24) and shows <c>-- [Q quit|D dump|right]</c>, ending with a carriage return and no line feed, and
/// waits for a key; the keys typed into the pager are consumed by it, so the first characters of the next command are lost. A <c>q</c> that is written when no pager showed lands on the command line, and the next line is
/// rejected with <c>expected end of command</c>. The driver therefore never writes <c>q</c> unless the pager prompt was seen, and never writes a line while the pager waits. These are checked as invariants at the device,
/// at the moment each write arrives, over whatever the driver does.
/// </para>
/// <para>
/// Safe Mode is entered and left with Ctrl-X (<c>0x18</c>); the prompt then ends in <c>&lt;SAFE&gt; </c> instead of <c>&gt; </c>, and the device sends <c>ESC [ c</c> after the prompt that takes it. A session must read
/// to the Safe Mode prompt like to any other.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class MikroTikPagerTests
{
	private const string DEVICE_TYPE = "mikrotik_routeros";

	private const string BRIDGE_ADD = "/interface bridge add name=br-lab";

	private const string VLAN_ADD = "/interface vlan add name=vlan-lab vlan-id=10 interface=br-lab";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>The invariants of the pager, checked by the device as each write arrives.</summary>
	private sealed class PagerWatch
	{
		/// <summary>Gets or sets whether a <c>q</c> arrived while no pager prompt was showing.</summary>
		public bool PagerKeyOutsideThePager { get; set; }

		/// <summary>Gets or sets whether a line (a write with a line break) arrived while the pager waited for a key.</summary>
		public bool LineAtThePager { get; set; }

		/// <summary>Gets or sets how many writes arrived while the pager waited.</summary>
		public int WritesAtThePager { get; set; }
	}

	private static PagerWatch Watch(MikroTikScript device, ScriptedDeviceTransport transport)
	{
		PagerWatch watch = new();
		Func<string, IReadOnlyList<ScriptChunk>?> inner = transport.Responder!;
		transport.Responder = data =>
		{
			if (device.AtPager)
			{
				watch.WritesAtThePager++;
				watch.LineAtThePager |= data.Contains('\r', StringComparison.Ordinal);
			}
			else
			{
				watch.PagerKeyOutsideThePager |= data.StartsWith('q');
			}

			return inner(data);
		};
		return watch;
	}

	#region The pager

	/// <summary>
	/// Verifies that no pager key is written for a command that never paged: at the default terminal the driver runs the commands it needs (identity, resource, a listing with <c>without-paging</c>, the export) and not
	/// one write is a <c>q</c>.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_AtTheDefaultTerminal_WritesNoPagerKeyWhenNoPagerShowed()
	{
		// Arrange
		MikroTikScript device = new(terminal: MikroTikScript.TerminalStyle.Default);
		ScriptedDeviceTransport transport = device.Attach(_time);
		PagerWatch watch = Watch(device, transport);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult identity = await session.SendCommandAsync("/system identity print", null, Ct);
		CommandResult resource = await session.SendCommandAsync("/system resource print", null, Ct);
		CommandResult routes = await session.SendCommandAsync("/ip route print detail without-paging", null, Ct);
		string export = await session.GetConfigAsync(ConfigSource.Running, Ct);

		// Assert
		Assert.Equal("name: CHR", identity.Output.Trim('\r', '\n').Trim());
		Assert.Contains("version: 7.23.8 (long-term)", resource.Output, StringComparison.Ordinal);
		Assert.Contains("dst-address=0.0.0.0/0", routes.Output, StringComparison.Ordinal);
		Assert.Contains("add interface=ether1 name=client1", export, StringComparison.Ordinal);
		Assert.DoesNotContain(transport.Writes.Skip(writesAfterOpen), static write => write.StartsWith('q'));
		Assert.False(watch.PagerKeyOutsideThePager);
		Assert.Equal(0, watch.WritesAtThePager);
	}

	/// <summary>
	/// Verifies, at the sized login (the login name carries the size options), that the prints which page at the default terminal (<c>/ip route print detail</c> and <c>/ip firewall filter print</c> without
	/// <c>without-paging</c>, and <c>/log print</c>) end at the command prompt, as captured: no pager shows, so no key is written to one.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_AtTheSizedLogin_PrintsWithoutTheOptionDoNotPage()
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		PagerWatch watch = Watch(device, transport);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult routes = await session.SendCommandAsync("/ip route print detail", null, Ct);
		CommandResult filters = await session.SendCommandAsync("/ip firewall filter print", null, Ct);
		CommandResult log = await session.SendCommandAsync("/log print", null, Ct);

		// Assert
		Assert.Contains("dst-address=10.0.2.0/24", routes.Output, StringComparison.Ordinal);
		Assert.Contains("Flags: X - DISABLED, I - INVALID; D - DYNAMIC", filters.Output, StringComparison.Ordinal);
		Assert.Contains("system,info router rebooted", log.Output, StringComparison.Ordinal);
		Assert.Equal(["/ip route print detail\r", "/ip firewall filter print\r", "/log print\r"], transport.Writes.Skip(writesAfterOpen).Where(static write => !string.IsNullOrWhiteSpace(write)));
		Assert.False(watch.PagerKeyOutsideThePager);
		Assert.Equal(0, watch.WritesAtThePager);
	}

	/// <summary>
	/// Verifies, for a <c>print</c> without <c>without-paging</c> at the default terminal, which stops at the pager prompt: whatever the driver does about it, it writes no line while the pager waits and no <c>q</c> before
	/// the pager showed, and the session is usable afterwards (the next command gets its own reply, not the keys of the pager). The only way out of the pager that was captured is <c>q</c>.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenAPagerPromptShows_WritesNoLineWhileItWaitsAndRecovers()
	{
		// Arrange
		MikroTikScript device = new(terminal: MikroTikScript.TerminalStyle.Default);
		ScriptedDeviceTransport transport = device.Attach(_time);
		PagerWatch watch = Watch(device, transport);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);

		// Act
		Exception? outcome = await Record.ExceptionAsync(() => session.SendCommandAsync("/ip route print detail", null, Ct));
		CommandResult next = await session.SendCommandAsync("/system identity print", null, Ct);

		// Assert
		Assert.True(watch.WritesAtThePager > 0 || outcome is not null, "The pager showed and the driver neither answered it nor reported it.");
		Assert.False(watch.LineAtThePager, "A line was written while the pager waited for a key; the pager consumes it.");
		Assert.False(watch.PagerKeyOutsideThePager, "A q was written when no pager prompt was showing; it lands on the command line.");
		Assert.False(device.AtPager);
		Assert.Equal("name: CHR", next.Output.Trim('\r', '\n').Trim());
	}

	/// <summary>
	/// Verifies that a command whose output stopped at the pager is reported as failed, because the output it would return stops at a screenful: the exception is a read failure that a retry cannot cure, the quit key
	/// is the only thing written after the command (once, with no line break), and the pager is left.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenAPagerPromptShows_ReportsTheOutputAsIncompleteAfterLeavingThePager()
	{
		// Arrange
		MikroTikScript device = new(terminal: MikroTikScript.TerminalStyle.Default);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		DeviceReadException failure = await Assert.ThrowsAsync<DeviceReadException>(() => session.SendCommandAsync("/ip route print detail", null, Ct));

		// Assert
		string[] written = [.. transport.Writes.Skip(writesAfterOpen).Where(static write => !string.IsNullOrWhiteSpace(write))];
		Assert.False(failure.IsRetriable);
		Assert.Equal(["/ip route print detail\r", "q"], written);
		Assert.False(device.AtPager);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies the same for a configuration line: the line that paged is rejected with the text of the pager prompt, the pager is left with the quit key, the lines after it are not written, and the next command is
	/// answered.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenALinePages_RejectsTheLineAndDoesNotWriteTheNextOne()
	{
		// Arrange
		MikroTikScript device = new(terminal: MikroTikScript.TerminalStyle.Default);
		ScriptedDeviceTransport transport = device.Attach(_time);
		PagerWatch watch = Watch(device, transport);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["/ip route print detail", "/system identity set name=never"], null, Ct));
		CommandResult next = await session.SendCommandAsync("/system identity print", null, Ct);

		// Assert
		string[] written = [.. transport.Writes.Skip(writesAfterOpen).Where(static write => !string.IsNullOrWhiteSpace(write))];
		Assert.Equal(0, failure.LineIndex);
		Assert.Contains("-- [Q quit|D dump|right]", failure.MatchedError, StringComparison.Ordinal);
		Assert.Equal(["/ip route print detail\r", "q", "/system identity print\r"], written);
		Assert.False(watch.LineAtThePager);
		Assert.False(watch.PagerKeyOutsideThePager);
		Assert.False(device.AtPager);
		Assert.Empty(device.Applied);
		Assert.Equal("name: CHR", next.Output.Trim('\r', '\n').Trim());
	}

	#endregion

	#region Safe Mode

	/// <summary>
	/// Verifies that a session reads to the Safe Mode prompt after Ctrl-X took the session (the <c>ESC [ c</c> the device sends after that prompt does not disturb the next command), runs commands in it with clean
	/// output, and reads to the normal prompt again after the second Ctrl-X released it.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_InSafeMode_ReadsToTheSafePromptAndBackToTheNormalOne()
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);

		// Act
		await session.WriteAsync("\u0018", Ct);
		string taken = await session.ReadUntilPatternAsync(@"\[admin@CHR\] <SAFE> ", cancellationToken: Ct);
		CommandResult inSafeMode = await session.SendCommandAsync("/system identity print", null, Ct);
		await session.WriteAsync("\u0018", Ct);
		string released = await session.ReadUntilPatternAsync(@"\[admin@CHR\] > ", cancellationToken: Ct);
		CommandResult afterwards = await session.SendCommandAsync("/system identity print", null, Ct);

		// Assert
		Assert.Contains("Taking Safe Mode session... Success!", taken, StringComparison.Ordinal);
		Assert.Contains("Releasing Safe Mode... Success!", released, StringComparison.Ordinal);
		Assert.Equal("name: CHR", inSafeMode.Output.Trim('\r', '\n').Trim());
		Assert.DoesNotContain('\u001b', inSafeMode.Output);
		Assert.Contains("[admin@CHR]", inSafeMode.Prompt, StringComparison.Ordinal);
		Assert.Equal("name: CHR", afterwards.Output.Trim('\r', '\n').Trim());
		Assert.False(device.InSafeMode);
	}

	/// <summary>
	/// Verifies that configuration lines are sent in Safe Mode like anywhere else: the prompt that ends in <c>&lt;SAFE&gt; </c> ends each reply (the disable of the VLAN in Safe Mode was captured), the prompt follows
	/// an identity set at once, and the lines are on the device when they are accepted.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_InSafeMode_ReadsEachReplyToTheSafePrompt()
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);
		await session.WriteAsync("\u0018", Ct);
		_ = await session.ReadUntilPatternAsync(@"\[admin@CHR\] <SAFE> ", cancellationToken: Ct);

		// Act
		ConfigResult result = await session.SendConfigAsync([BRIDGE_ADD, VLAN_ADD, "/interface disable vlan-lab", "/system identity set name=lab1"], null, Ct);

		// Assert
		Assert.True(device.InSafeMode);
		Assert.Equal([BRIDGE_ADD, VLAN_ADD, "/interface disable vlan-lab", "/system identity set name=lab1"], device.Applied);
		Assert.False(result.ErrorDetected);
		Assert.Equal("[admin@lab1] <SAFE> ", device.Prompt);
	}

	#endregion
}
