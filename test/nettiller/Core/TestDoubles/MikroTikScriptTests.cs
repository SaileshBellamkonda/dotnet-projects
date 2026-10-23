// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the simulator <see cref="MikroTikScript"/> itself, written without a driver: every reply of the device is the member of <see cref="MikroTikCaptures"/> it was captured as, byte for byte, so a test of a
/// driver that passes over the simulator has read what a real RouterOS 7.23.8 sent.
/// </summary>
/// <remarks>
/// These tests exercise the test double and not the driver, so they pass whether or not the <c>mikrotik_routeros</c> driver exists.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class MikroTikScriptTests
{
	private const string BRIDGE_ADD = "/interface bridge add name=br-lab";

	private const string VLAN_ADD = "/interface vlan add name=vlan-lab vlan-id=10 interface=br-lab";

	private const string EOIP_ADD = "/interface eoip add name=eoip-lab remote-address=10.99.99.1 tunnel-id=7";

	private const string WHERE = "/interface print terse without-paging where name=";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private static async Task<string> SayAsync(ScriptedDeviceTransport transport, string data)
	{
		await transport.WriteAsync(data, Ct);
		return transport.ReadAvailable();
	}

	private ScriptedDeviceTransport Started(MikroTikScript device)
	{
		ScriptedDeviceTransport transport = device.Attach(_time);
		_ = transport.ReadAvailable();
		return transport;
	}

	/// <summary>
	/// Verifies that a session starts at the tail of the login the captures hold: the sized login with a password set (no password-change prompt, only the answer to the licence question), and the login without
	/// options, where the prompt is drawn padded with spaces and then again.
	/// </summary>
	[Fact]
	public void Attach_PlaysTheCapturedTailOfTheLogin()
	{
		// Arrange
		ScriptedDeviceTransport sized = new MikroTikScript().Attach(_time);
		ScriptedDeviceTransport standard = new MikroTikScript(terminal: MikroTikScript.TerminalStyle.Default).Attach(_time);

		// Act & Assert
		Assert.Equal(MikroTikCaptures.SizedFirstLoginAfterLicenceAnswer, sized.ReadAvailable());
		Assert.Equal(MikroTikCaptures.DefaultLoginWideBannerTail, standard.ReadAvailable());
	}

	/// <summary>
	/// Verifies that the commands whose reply is a capture play it back byte for byte.
	/// </summary>
	/// <param name="command">The command.</param>
	/// <param name="capture">The name of the capture in <see cref="MikroTikCaptures"/>.</param>
	[Theory]
	[InlineData("/system resource print", nameof(MikroTikCaptures.SizedSystemResourcePrint))]
	[InlineData("/system resource print without-paging", nameof(MikroTikCaptures.SizedSystemResourcePrintWithoutPaging))]
	[InlineData("/system identity print", nameof(MikroTikCaptures.SizedSystemIdentityPrint))]
	[InlineData("/interface print terse without-paging", nameof(MikroTikCaptures.SizedInterfacePrintTerse))]
	[InlineData("/interface print terse without-paging where name=ether1", nameof(MikroTikCaptures.SizedInterfacePrintTerseWhereEther1))]
	[InlineData("/interface print terse without-paging where name=nosuch", nameof(MikroTikCaptures.SizedInterfacePrintTerseWhereNoSuchItem))]
	[InlineData("/interface disable nosuch", nameof(MikroTikCaptures.SizedInterfaceDisableNoSuchItem))]
	[InlineData("/interface enable nosuch", nameof(MikroTikCaptures.SizedInterfaceEnableNoSuchItem))]
	[InlineData("/ip route print detail", nameof(MikroTikCaptures.SizedIpRoutePrintDetail))]
	[InlineData("/ip firewall filter print", nameof(MikroTikCaptures.SizedIpFirewallFilterPrint))]
	[InlineData("/log print", nameof(MikroTikCaptures.SizedLogPrint))]
	[InlineData("/system routerboard print", nameof(MikroTikCaptures.SystemRouterboardPrintOnVirtualRouter))]
	[InlineData("/ip address print without-paging", nameof(MikroTikCaptures.IpAddressPrint))]
	[InlineData("/interface print without-paging", nameof(MikroTikCaptures.InterfacePrint))]
	[InlineData("/export", nameof(MikroTikCaptures.Export))]
	[InlineData("/export terse", nameof(MikroTikCaptures.ExportTerse))]
	[InlineData("/bogus", nameof(MikroTikCaptures.BadCommandName))]
	[InlineData("/interface print bogus", nameof(MikroTikCaptures.BadParameter))]
	public async Task Write_OfACapturedCommand_PlaysTheCaptureBackByteForByte(string command, string capture)
	{
		// Arrange
		string expected = (string)typeof(MikroTikCaptures).GetProperty(capture)!.GetValue(null)!;
		ScriptedDeviceTransport transport = Started(new MikroTikScript());

		// Act
		string reply = await SayAsync(transport, command + "\n");

		// Assert
		Assert.Equal(expected, reply);
	}

	/// <summary>
	/// Verifies the lab of the sized login: the three interfaces are added, the listing shows them, the reads that name one interface answer for the VLAN while it runs, is disabled and is enabled again and for the
	/// tunnel, a read of a name the device does not have answers with the blank line, and the failures of the device (a name that is taken, an interface that does not exist, an address that is not valid) and the export
	/// are the captured ones.
	/// </summary>
	[Fact]
	public async Task Write_OfTheLabCommands_PlaysTheCapturedRepliesOfTheSizedLoginInTheirOrder()
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = Started(device);

		// Act & Assert
		Assert.Equal(MikroTikCaptures.SizedInterfaceBridgeAdd, await SayAsync(transport, BRIDGE_ADD + "\n"));
		Assert.Equal(MikroTikCaptures.SizedFailureAlreadyHave, await SayAsync(transport, BRIDGE_ADD + "\n"));
		Assert.Equal(MikroTikCaptures.SizedInterfaceVlanAdd, await SayAsync(transport, VLAN_ADD + "\n"));
		Assert.Equal(MikroTikCaptures.SizedInterfaceEoipAdd, await SayAsync(transport, EOIP_ADD + "\n"));
		Assert.Equal(MikroTikCaptures.SizedInputDoesNotMatchVlan, await SayAsync(transport, "/interface vlan add name=v2 vlan-id=11 interface=nosuch\n"));
		Assert.Equal(MikroTikCaptures.SizedInputDoesNotMatchAddress, await SayAsync(transport, "/ip address add address=192.0.2.9/24 interface=nosuch\n"));
		Assert.Equal(MikroTikCaptures.SizedInvalidValueForArgument, await SayAsync(transport, "/ip address add address=300.1.1.1/24 interface=br-lab\n"));
		Assert.Equal(MikroTikCaptures.SizedInterfacePrintTerseWithLabInterfaces, await SayAsync(transport, "/interface print terse without-paging\n"));
		Assert.Equal(MikroTikCaptures.SizedInterfacePrintTerseWhereVlan, await SayAsync(transport, WHERE + "vlan-lab\n"));
		Assert.Equal(MikroTikCaptures.SizedInterfacePrintTerseWhereEoip, await SayAsync(transport, WHERE + "eoip-lab\n"));
		Assert.Equal(MikroTikCaptures.SizedExport, await SayAsync(transport, "/export\n"));
		Assert.Equal(MikroTikCaptures.SizedInterfaceDisableVlan, await SayAsync(transport, "/interface disable vlan-lab\n"));
		Assert.Equal(MikroTikCaptures.SizedInterfacePrintTerseWhereVlanDisabled, await SayAsync(transport, WHERE + "vlan-lab\n"));
		Assert.Equal(MikroTikCaptures.SizedInterfacePrintWhereVlanDisabled, await SayAsync(transport, "/interface print without-paging where name=vlan-lab\n"));
		Assert.Equal(MikroTikCaptures.SizedInterfaceEnableVlan, await SayAsync(transport, "/interface enable vlan-lab\n"));
		Assert.Equal(MikroTikCaptures.SizedInterfacePrintTerseWhereVlanEnabled, await SayAsync(transport, WHERE + "vlan-lab\n"));
		Assert.Equal(MikroTikCaptures.SizedInterfacePrintTerseWhereNoSuchItem.Replace("nosuch", "ether99", StringComparison.Ordinal), await SayAsync(transport, WHERE + "ether99\n"));
		Assert.Equal(MikroTikCaptures.SizedInterfaceDisableNoSuchItem.Replace("nosuch", "nosuchinterface", StringComparison.Ordinal), await SayAsync(transport, "/interface disable nosuchinterface\n"));
		Assert.Equal([BRIDGE_ADD, VLAN_ADD, EOIP_ADD, "/interface disable vlan-lab", "/interface enable vlan-lab"], device.Applied);
	}

	/// <summary>
	/// Verifies that the whole list after the VLAN was disabled and enabled again is the one captured at 24 x 80 (the sized login captured the reads of one interface for those states), and that a read the script
	/// has no capture for throws instead of printing text that no device printed.
	/// </summary>
	[Fact]
	public async Task Write_OfAReadWithoutACapture_ThrowsInsteadOfInventingText()
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = Started(device);
		_ = await SayAsync(transport, BRIDGE_ADD + "\n");
		_ = await SayAsync(transport, VLAN_ADD + "\n");
		_ = await SayAsync(transport, EOIP_ADD + "\n");
		_ = await SayAsync(transport, "/interface disable vlan-lab\n");

		// Act & Assert
		Assert.Equal(MikroTikCaptures.InterfacePrintTerseAfterDisable, await SayAsync(transport, "/interface print terse without-paging\n"));
		await Assert.ThrowsAsync<InvalidOperationException>(async () => await SayAsync(transport, WHERE + "br-lab\n"));
		await Assert.ThrowsAsync<InvalidOperationException>(async () => await SayAsync(transport, "/export\n"));
	}

	/// <summary>
	/// Verifies that at the default terminal the echo of the long command wraps at 80 columns, as captured, and that the sized terminal does not wrap it.
	/// </summary>
	[Fact]
	public async Task Write_OfTheEoipCommand_WrapsTheEchoOnlyAtTheDefaultTerminal()
	{
		// Arrange
		ScriptedDeviceTransport standard = Started(new MikroTikScript(terminal: MikroTikScript.TerminalStyle.Default));
		ScriptedDeviceTransport sized = Started(new MikroTikScript());

		// Act
		string wrapped = await SayAsync(standard, EOIP_ADD + "\n");
		string unwrapped = await SayAsync(sized, EOIP_ADD + "\n");

		// Assert
		Assert.Equal(MikroTikCaptures.InterfaceEoipAdd, wrapped);
		Assert.Equal(MikroTikCaptures.SizedInterfaceEoipAdd, unwrapped);
		Assert.Contains("tunnel\r\n-id=7", wrapped, StringComparison.Ordinal);
		Assert.DoesNotContain("tunnel\r\n-id=7", unwrapped, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the login without options at the wide terminal: the typed line is echoed twice around the redraw of the prompt, and the identity print, the disable of the VLAN and the list of the interfaces after the VLAN
	/// was enabled again are the captures of that login.
	/// </summary>
	[Fact]
	public async Task Write_AtTheDefaultTerminal_PlaysTheCapturesOfTheLoginWithoutOptions()
	{
		// Arrange
		MikroTikScript device = new(terminal: MikroTikScript.TerminalStyle.Default);
		ScriptedDeviceTransport transport = Started(device);

		// Act & Assert
		Assert.Equal(MikroTikCaptures.DefaultLoginWideIdentityPrint, await SayAsync(transport, "/system identity print\n"));
		_ = await SayAsync(transport, BRIDGE_ADD + "\n");
		_ = await SayAsync(transport, VLAN_ADD + "\n");
		_ = await SayAsync(transport, EOIP_ADD + "\n");
		Assert.Equal(MikroTikCaptures.DefaultLoginWideInterfaceDisable, await SayAsync(transport, "/interface disable vlan-lab\n"));
		Assert.Equal(MikroTikCaptures.InterfaceEnableVlan, await SayAsync(transport, "/interface enable vlan-lab\n"));
		Assert.Equal(MikroTikCaptures.DefaultLoginWideInterfacePrintTerse, await SayAsync(transport, "/interface print terse without-paging\n"));
	}

	/// <summary>
	/// Verifies the question of a missing argument: the device asks and prints no command prompt, the next line is taken as the value and ends in the captured error, Ctrl-C and a bare Enter end the question with
	/// <c>Script Error: action cancelled</c> and the prompt, Ctrl-C at the command prompt draws a new prompt, and the session is usable afterwards.
	/// </summary>
	[Fact]
	public async Task Write_OfACommandWithAMissingArgument_AsksAndTakesTheNextLineTheInterruptOrAnEnter()
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = Started(device);
		string question = "/ip address add address=1.2.3.4\n";

		// Act & Assert
		Assert.Equal(MikroTikCaptures.SizedMissingArgumentQuestion, await SayAsync(transport, question));
		Assert.True(device.AwaitsArgument);
		Assert.Equal(MikroTikCaptures.ScriptErrorActionCancelled, await SayAsync(transport, "/ip address add address=notanaddress interface=ether1\n"));
		Assert.False(device.AwaitsArgument);
		Assert.Equal(["/ip address add address=notanaddress interface=ether1"], device.ConsumedAsArgument);
		Assert.Equal(MikroTikCaptures.SizedMissingArgumentQuestion, await SayAsync(transport, question));
		Assert.Equal(MikroTikCaptures.SizedCtrlCAtTheQuestion, await SayAsync(transport, "\u0003"));
		Assert.False(device.AwaitsArgument);
		Assert.Equal(MikroTikCaptures.SizedIdentityPrintAfterCtrlC, await SayAsync(transport, "/system identity print\n"));
		Assert.Equal(MikroTikCaptures.SizedMissingArgumentQuestion, await SayAsync(transport, question));
		Assert.Equal(MikroTikCaptures.SizedEnterAtTheQuestion, await SayAsync(transport, "\n"));
		Assert.False(device.AwaitsArgument);
		Assert.Equal(MikroTikCaptures.SizedCtrlCAtThePrompt, await SayAsync(transport, "\u0003"));
		Assert.Equal(2, device.Interrupts);
		Assert.Empty(device.Applied);
	}

	/// <summary>
	/// Verifies Safe Mode of the sized login: Ctrl-X takes the session and the prompt ends in the Safe Mode marker, a command in it plays the capture (the disable of the VLAN, the identity print), and the second
	/// Ctrl-X releases it.
	/// </summary>
	[Fact]
	public async Task Write_OfCtrlX_TakesAndReleasesSafeMode()
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = Started(device);
		_ = await SayAsync(transport, BRIDGE_ADD + "\n");
		_ = await SayAsync(transport, VLAN_ADD + "\n");

		// Act & Assert
		Assert.Equal(MikroTikCaptures.SizedSafeModeEnter, await SayAsync(transport, "\u0018"));
		Assert.True(device.InSafeMode);
		Assert.Equal(MikroTikCaptures.SafeModeIdentityPrint, await SayAsync(transport, "/system identity print\n"));
		Assert.Equal(MikroTikCaptures.SizedSafeModeInterfaceDisable, await SayAsync(transport, "/interface disable vlan-lab\n"));
		Assert.Equal(MikroTikCaptures.SizedSafeModeLeave, await SayAsync(transport, "\u0018"));
		Assert.False(device.InSafeMode);
	}

	/// <summary>
	/// Verifies the pager: at the default terminal a long listing stops at the pager prompt, q ends it with the prompt, and a q written when no pager showed stays on the command line and spoils the next line; at the
	/// sized login the same listing does not page.
	/// </summary>
	[Fact]
	public async Task Write_AtTheDefaultTerminal_PagesALongListingAndKeepsAStrayQOnTheCommandLine()
	{
		// Arrange
		MikroTikScript device = new(terminal: MikroTikScript.TerminalStyle.Default);
		ScriptedDeviceTransport transport = Started(device);
		MikroTikScript sizedDevice = new();
		ScriptedDeviceTransport sized = Started(sizedDevice);

		// Act & Assert
		Assert.Equal(MikroTikCaptures.PagedRoutePrintDetail, await SayAsync(transport, "/ip route print detail\n"));
		Assert.True(device.AtPager);
		Assert.Equal(MikroTikCaptures.PagedRoutePrintDetailAfterQ, await SayAsync(transport, "q"));
		Assert.False(device.AtPager);
		Assert.Equal(MikroTikCaptures.PagedExportAfterQ, await SayAsync(transport, "q"));
		Assert.Equal(MikroTikCaptures.IdentityPrintAfterQAtPrompt, await SayAsync(transport, "/system identity print\n"));
		Assert.Equal(MikroTikCaptures.SizedIpRoutePrintDetail, await SayAsync(sized, "/ip route print detail\n"));
		Assert.False(sizedDevice.AtPager);
	}

	/// <summary>
	/// Verifies that the identity is in the prompt at once after it is set (to a name with a space as well, which the prompt shows with its space), and that the print that follows shows the new name.
	/// </summary>
	[Fact]
	public async Task Write_OfTheIdentitySet_ChangesThePromptAndThePrint()
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = Started(device);

		// Act & Assert
		Assert.Equal(MikroTikCaptures.IdentitySet, await SayAsync(transport, "/system identity set name=lab1\n"));
		Assert.Equal("[admin@lab1] > ", device.Prompt);
		Assert.Equal(MikroTikCaptures.SystemIdentityPrintAfterSet, await SayAsync(transport, "/system identity print\n"));
		Assert.Equal(MikroTikCaptures.SizedIdentitySetWithSpace, await SayAsync(transport, "/system identity set name=\"my router\"\n"));
		Assert.Equal("[admin@my router] > ", device.Prompt);
		Assert.Equal(MikroTikCaptures.SizedIdentityPrintWithSpace, await SayAsync(transport, "/system identity print\n"));
		Assert.Equal(MikroTikCaptures.SizedIdentitySetBack, await SayAsync(transport, "/system identity set name=CHR\n"));
		Assert.Equal("[admin@CHR] > ", device.Prompt);
	}

	/// <summary>
	/// Verifies that a command the script has no capture for is answered with the error of the device for an unknown command, and that a canned output replaces the capture.
	/// </summary>
	[Fact]
	public async Task Write_OfAnUnknownCommandOrACannedOne_AnswersWithTheErrorOrTheOutput()
	{
		// Arrange
		MikroTikScript device = new();
		device.ShowOutputs["/system note print"] = ["note: lab"];
		ScriptedDeviceTransport transport = Started(device);

		// Act & Assert
		Assert.Equal(MikroTikCaptures.BadCommandName.Replace("/bogus", "/frobnicate", StringComparison.Ordinal).Replace("bogus (line 1 column 2)", "frobnicate (line 1 column 2)", StringComparison.Ordinal), await SayAsync(transport, "/frobnicate\n"));
		Assert.Equal("/system note print\r\n\rnote: lab\r\r\n\r\r\r\u001b[9999B[admin@CHR] > ", await SayAsync(transport, "/system note print\n"));
	}

	/// <summary>
	/// Verifies the listing that the detection tests give as the reply to the probe: the lines the device printed to <c>/system resource print without-paging</c>, between the echo and the prompt, each padded with spaces.
	/// </summary>
	[Fact]
	public void ResourcePrintListing_OfTheDetectionDevice_IsTheListingOfTheCapture()
	{
		// Act
		string listing = DetectionDevices.ResourcePrintListing();

		// Assert
		Assert.StartsWith("                   uptime: ", listing, StringComparison.Ordinal);
		Assert.Contains("version: 7.23.8 (long-term)", listing, StringComparison.Ordinal);
		Assert.Matches("platform: MikroTik +$", listing);
		Assert.DoesNotContain("/system resource print", listing, StringComparison.Ordinal);
		Assert.DoesNotContain("[admin@", listing, StringComparison.Ordinal);
	}
}
