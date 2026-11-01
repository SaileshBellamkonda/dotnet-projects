// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.MikroTik;

/// <summary>
/// Tests of how the <c>mikrotik_routeros</c> driver finds that RouterOS rejected a command. RouterOS gives no error code and no exit status (an exec channel reports 0 for a failed command as well): a rejection is a
/// plain line of text, and the prompt follows it.
/// </summary>
/// <remarks>
/// <para>
/// The texts are those of the captures in <see cref="MikroTikCaptures"/>: <c>bad command name</c>, <c>bad parameter</c>, <c>no such item</c> (for <c>disable</c> and for <c>enable</c>), <c>expected end of command</c>,
/// <c>Script Error</c>, <c>failure:</c> (a bridge whose name is taken), <c>input does not match any value of interface</c> and <c>invalid value for argument</c>. A pattern must not take a line of a listing, of an
/// export or of the log for a rejection: the rejection is the whole text of a line, at the start of the line. The reply to a read that names an interface the device does not have is not a rejection either: it is the
/// blank line and the prompt, and the classifier of the port flow reads it.
/// </para>
/// <para>
/// Rule for a platform without a configuration mode (the descriptor has none, so it cannot scope an error pattern to a configuration line): like the Fortinet driver, the driver class of this platform overrides
/// <see cref="DeviceDriver.DefaultErrorPattern"/> and the descriptor keeps <c>Config == null</c> (see <c>MikroTikPlatformTests</c>).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class MikroTikErrorTests
{
	private const string DEVICE_TYPE = "mikrotik_routeros";

	private const string BRIDGE_ADD = "/interface bridge add name=br-lab";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies, for each captured rejection, that a configuration line the device rejects ends the send with a <see cref="DeviceConfigException"/> that names the line and the matched error without quoting device
	/// text in its message, and that the session is usable afterwards.
	/// </summary>
	/// <param name="line">The line the device rejects (the bridge <c>br-lab</c> exists when it is sent).</param>
	/// <param name="matched">The start of the text the device printed.</param>
	[Theory]
	[InlineData("/bogus", "bad command name")]
	[InlineData("/interface print bogus", "bad parameter")]
	[InlineData("/interface disable nosuchinterface", "no such item")]
	[InlineData("/interface enable nosuch", "no such item")]
	[InlineData(BRIDGE_ADD, "failure:")]
	[InlineData("/interface vlan add name=v2 vlan-id=11 interface=nosuch", "input does not match any value of interface")]
	[InlineData("/ip address add address=192.0.2.9/24 interface=nosuch", "input does not match any value of interface")]
	[InlineData("/ip address add address=300.1.1.1/24 interface=br-lab", "invalid value for argument address")]
	public async Task SendConfigAsync_WithALineTheDeviceRejects_ThrowsDeviceConfigException(string line, string matched)
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);
		await session.SendConfigAsync([BRIDGE_ADD], null, Ct);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync([line], null, Ct));
		CommandResult next = await session.SendCommandAsync("/system identity print", null, Ct);

		// Assert
		Assert.Equal(line, failure.Command);
		Assert.Contains(matched, failure.MatchedError, StringComparison.Ordinal);
		Assert.DoesNotContain(line, failure.Message, StringComparison.Ordinal);
		Assert.Equal("name: CHR", next.Output.Trim('\r', '\n').Trim());
		Assert.Equal([BRIDGE_ADD], device.Applied);
	}

	/// <summary>
	/// Verifies that the send stops at the rejected line: the lines before it are on the device (nothing is staged, so nothing is rolled back), the line after it is never written, and no command is written to undo
	/// anything.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenALineIsRejected_DoesNotWriteTheLinesAfterIt()
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);
		int writesAfterOpen = transport.Writes.Count;
		string[] lines = ["/interface bridge add name=br-lab", "/bogus", "/interface vlan add name=vlan-lab vlan-id=10 interface=br-lab"];

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(lines, null, Ct));

		// Assert
		string[] sent = [.. transport.Writes.Skip(writesAfterOpen).Where(static write => !string.IsNullOrWhiteSpace(write)).Select(static write => write.TrimEnd('\r'))];
		Assert.Equal("/bogus", failure.Command);
		Assert.Equal(["/interface bridge add name=br-lab", "/bogus"], sent);
		Assert.Equal(["/interface bridge add name=br-lab"], device.Applied);
	}

	/// <summary>
	/// Verifies that <c>/system routerboard print</c>, which is an error on a virtual router, is a rejection like the others when it is sent as a line: the driver does not depend on it.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithTheRouterboardPrintOfAVirtualRouter_IsRejected()
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["/system routerboard print"], null, Ct));

		// Assert
		Assert.Contains("bad command name", failure.MatchedError, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the default error pattern matches every rejection text of the captures (as a line of its own, with the line ends of the wire and of the exec channel), and no output of a command that succeeded,
	/// a line of a listing or an export that merely holds the words, or a notice that is no rejection.
	/// </summary>
	[Fact]
	public void DefaultErrorPattern_MatchesTheCapturedRejectionsAndNoOutputOfASuccess()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(DEVICE_TYPE);
		string[] rejections =
		[
			// Captured: BadCommandName, ExecBadCommandName (the exec channel ends the line with a line feed alone), BadParameter, InterfaceDisableNoSuchItem, SizedInterfaceEnableNoSuchItem, IdentityPrintAfterQAtPrompt,
			// ScriptErrorActionCancelled, SizedFailureAlreadyHave, SizedInputDoesNotMatchVlan (and SizedInputDoesNotMatchAddress), SizedInvalidValueForArgument.
			"bad command name bogus (line 1 column 2)\r\n",
			"bad command name bogus (line 1 column 2)\n",
			"bad parameter bogus (line 1 column 23)\r\n",
			"no such item\r\n",
			"expected end of command (line 1 column 2)\r\n",
			"Script Error: action cancelled\r\n",
			"failure: already have interface with name br-lab\r\n",
			"input does not match any value of interface\r\n",
			"invalid value for argument address\r\n",
		];
		string[] successes =
		[
			// Captured: the identity, an interface line, the export header and body, a resource line, a notice of Safe Mode, the pager prompt.
			"  name: CHR\r\n",
			"0 R name=ether1 default-name=ether1 type=ether mtu=1500 actual-mtu=1500 vrf=main mac-address=52:54:00:12:34:56 last-link-up-time=2026-10-31 06:21:39 link-downs=0\r\n",
			"# 2026-10-31 06:25:31 by RouterOS 7.23.8\r\n",
			"set [ find default-name=ether1 ] disable-running-check=no\r\n",
			"                   uptime: 1m19s\r\n",
			"Taking Safe Mode session... Success!\r\n",
			"-- [Q quit|D dump|right]\r",

			// The words of a rejection inside a line that is no rejection: a comment of a rule in an export.
			"/ip firewall filter add chain=input comment=\"bad parameter no such item\"\r\n",

			// unverified: not captured; the manufacturer documents a log line of a failed login that holds the word. The captured log (SizedLogPrint) holds no such line: see the test below.
			"system,error,critical login failure for user root from 10.0.0.1 via telnet\r\n",
		];

		// Act
		string pattern = driver.DefaultErrorPattern;
		Regex regex = new(pattern, RegexOptions.Multiline, TimeSpan.FromSeconds(1));

		// Assert
		Assert.NotEmpty(pattern);
		Assert.All(rejections, text => Assert.True(regex.IsMatch(text), $"The default error pattern must match '{text}'."));
		Assert.All(successes, text => Assert.False(regex.IsMatch(text), $"The default error pattern must not match '{text}'."));
	}

	/// <summary>
	/// Verifies, over the whole text of the captures with the characters of the terminal taken out (the escape sequences and the carriage returns), that the default error pattern fires on the reply of every captured
	/// rejection and on none of the captured replies that succeeded: the identity and resource prints, the lists of the interfaces (also the blank reply to a read of an interface the device does not have), the route and
	/// firewall prints, the export, the log, and the notices of Safe Mode and of Ctrl-C at the prompt. The log capture holds no text <c>failure</c> at all, so it is only a negative control of the pattern, not a test
	/// of the documented login failure line.
	/// </summary>
	[Fact]
	public void DefaultErrorPattern_FiresOnTheWholeReplyOfEveryCapturedRejectionAndOnNoCapturedSuccess()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(DEVICE_TYPE);
		string[] rejections =
		[
			MikroTikCaptures.BadCommandName,
			MikroTikCaptures.ExecBadCommandName,
			MikroTikCaptures.BadParameter,
			MikroTikCaptures.SystemRouterboardPrintOnVirtualRouter,
			MikroTikCaptures.InterfaceDisableNoSuchItem,
			MikroTikCaptures.SizedInterfaceDisableNoSuchItem,
			MikroTikCaptures.SizedInterfaceEnableNoSuchItem,
			MikroTikCaptures.IdentityPrintAfterQAtPrompt,
			MikroTikCaptures.ScriptErrorActionCancelled,
			MikroTikCaptures.SizedCtrlCAtTheQuestion,
			MikroTikCaptures.SizedEnterAtTheQuestion,
			MikroTikCaptures.SizedFailureAlreadyHave,
			MikroTikCaptures.SizedInputDoesNotMatchVlan,
			MikroTikCaptures.SizedInputDoesNotMatchAddress,
			MikroTikCaptures.SizedInvalidValueForArgument,
		];
		string[] successes =
		[
			MikroTikCaptures.SizedSystemResourcePrint,
			MikroTikCaptures.SizedSystemResourcePrintWithoutPaging,
			MikroTikCaptures.SizedSystemIdentityPrint,
			MikroTikCaptures.SizedIdentitySetWithSpace,
			MikroTikCaptures.SizedIdentityPrintWithSpace,
			MikroTikCaptures.SizedInterfacePrintTerse,
			MikroTikCaptures.SizedInterfacePrintTerseWithLabInterfaces,
			MikroTikCaptures.SizedInterfacePrintTerseWhereEther1,
			MikroTikCaptures.SizedInterfacePrintTerseWhereVlan,
			MikroTikCaptures.SizedInterfacePrintTerseWhereEoip,
			MikroTikCaptures.SizedInterfacePrintTerseWhereVlanDisabled,
			MikroTikCaptures.SizedInterfacePrintTerseWhereVlanEnabled,
			MikroTikCaptures.SizedInterfacePrintTerseWhereNoSuchItem,
			MikroTikCaptures.SizedInterfaceBridgeAdd,
			MikroTikCaptures.SizedInterfaceDisableVlan,
			MikroTikCaptures.SizedMissingArgumentQuestion,
			MikroTikCaptures.SizedCtrlCAtThePrompt,
			MikroTikCaptures.SizedIpRoutePrintDetail,
			MikroTikCaptures.SizedIpFirewallFilterPrint,
			MikroTikCaptures.SizedExport,
			MikroTikCaptures.SizedLogPrint,
			MikroTikCaptures.SizedSafeModeEnter,
			MikroTikCaptures.SizedSafeModeLeave,
			MikroTikCaptures.Export,
		];
		Regex regex = new(driver.DefaultErrorPattern, RegexOptions.Multiline, TimeSpan.FromSeconds(1));

		// Act
		string[] missed = [.. rejections.Where(capture => !regex.IsMatch(WithoutTerminalCharacters(capture)))];
		string[] falseAlarms = [.. successes.Where(capture => regex.IsMatch(WithoutTerminalCharacters(capture)))];

		// Assert
		Assert.NotEmpty(driver.DefaultErrorPattern);
		Assert.Empty(missed);
		Assert.Empty(falseAlarms);
		Assert.DoesNotContain("failure", MikroTikCaptures.SizedLogPrint, StringComparison.OrdinalIgnoreCase);
	}

	// A capture as the session hands its text to the pattern: no escape sequence, and the line ends are line feeds.
	private static string WithoutTerminalCharacters(string capture) =>
		Regex.Replace(capture, "\u001b\\[[0-9;]*[A-Za-z]", string.Empty, RegexOptions.None, TimeSpan.FromSeconds(1)).Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\r", string.Empty, StringComparison.Ordinal);
}
