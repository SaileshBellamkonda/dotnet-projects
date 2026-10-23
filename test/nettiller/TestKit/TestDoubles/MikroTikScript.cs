// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.TestDoubles;

/// <summary>
/// A small MikroTik RouterOS 7 CLI simulator for <see cref="ScriptedDeviceTransport"/>: the one-line prompt that carries the identity, the two terminal styles of a login (sized by the login-name options, or the
/// default one that pages and draws the prompt twice), Safe Mode, the pager, the question a command leaves open when an argument is missing, an interface table that changes with <c>disable</c> and <c>enable</c>, the
/// replies to the errors, and the export.
/// </summary>
/// <remarks>
/// <para>
/// Every reply is a member of <see cref="MikroTikCaptures"/> (a Cloud Hosted Router, RouterOS <c>7.23.8</c>), played back as the device sent it, ESC sequences and line breaks included, with the prompt and the identity
/// localized (<c>[admin@CHR]</c> becomes <c>[user@identity]</c>, and <c>&lt;SAFE&gt;</c> replaces <c>&gt;</c> in Safe Mode). RouterOS has no configuration mode: a command takes effect when Enter is pressed, so
/// nothing is staged, committed or saved, and <see cref="Applied"/> lists the commands that changed the device in the order they were accepted.
/// </para>
/// <para>
/// The sized login (the login name carries <c>+ct512w1000h</c>, the account has a password) is played from the <c>Sized</c> members, which were captured the way NetTiller connects; the default login (no options) is
/// played from the <c>DefaultLoginWide</c> members for the login, the identity print, the interface list of the lab and <c>/interface disable</c>. Where the device was captured at 24 x 80 only, the older member is
/// played and the line says so. Where a reply was not captured for the current state the script builds a labelled synthetic variant by substituting inside a captured member (the echoed command, the identity), or
/// throws an <see cref="InvalidOperationException"/> instead of printing text that no device printed: the interface table is the captured one (the three lab interfaces added together, and the VLAN disabled or
/// enabled again), and a read that names an interface answers for the captured ones and with the empty reply for a name the device does not have.
/// </para>
/// <para>
/// Not modelled (not captured): the licence question of a first login, a login with no password set (the forced password change), the pager of the default login at the wide terminal, keys other than <c>q</c> at the
/// pager prompt, paging of a command other than <c>/ip route print detail</c>, the interface table of a router with some of the lab interfaces, and the complete <c>/export verbose</c>.
/// </para>
/// </remarks>
internal sealed class MikroTikScript
{
	// The text of the captures that the script replaces by the identity of the instance.
	private const string CAPTURED_IDENTITY_FIELD = "name: CHR";

	private const string CAPTURED_ECHO_OF_UNKNOWN = "/bogus";

	private const string CAPTURED_UNKNOWN_ERROR = "bad command name bogus (line 1 column 2)";

	private const string CAPTURED_ADDRESS_WITHOUT_INTERFACE = "/ip address add address=1.2.3.4";

	private const string CAPTURED_ANSWER_TO_THE_QUESTION = "/ip address add address=notanaddress interface=ether1";

	private const string CAPTURED_NO_SUCH_ITEM_COMMAND = "/interface disable nosuchinterface";

	private const string CAPTURED_ENABLE_NO_SUCH_ITEM_COMMAND = "/interface enable nosuch";

	private const string CAPTURED_DISABLE_NO_SUCH_ITEM_COMMAND_SIZED = "/interface disable nosuch";

	private const string CAPTURED_IDENTITY_SET = "/system identity set name=lab1";

	private const string CAPTURED_IDENTITY_SET_SIZED = "/system identity set name=CHR";

	private const string CAPTURED_WHERE_NO_SUCH_ITEM = "/interface print terse without-paging where name=nosuch";

	private const string CAPTURED_INPUT_DOES_NOT_MATCH_VLAN = "/interface vlan add name=v2 vlan-id=11 interface=nosuch";

	private const string CAPTURED_INPUT_DOES_NOT_MATCH_ADDRESS = "/ip address add address=192.0.2.9/24 interface=nosuch";

	private const string CAPTURED_INVALID_ADDRESS = "/ip address add address=300.1.1.1/24 interface=br-lab";

	private const string CAPTURED_LAB_ADDRESS = "/ip address add address=192.0.2.1/24 interface=br-lab";

	private const string LAB_BRIDGE_ADD = "/interface bridge add name=br-lab";

	private const string LAB_VLAN_ADD = "/interface vlan add name=vlan-lab vlan-id=10 interface=br-lab";

	private const string LAB_EOIP_ADD = "/interface eoip add name=eoip-lab remote-address=10.99.99.1 tunnel-id=7";

	private const string LAB_VLAN = "vlan-lab";

	private const string PAGED_COMMAND = "/ip route print detail";

	private const string WHERE_TERSE = "/interface print terse without-paging where name=";

	private const string WHERE_TABLE = "/interface print without-paging where name=";

	private const string IDENTITY_SET = "/system identity set name=";

	// The commands whose reply is a capture of the sized login as it is (apart from the prompt): the key is the command the capture echoes.
	private static readonly Dictionary<string, string> _sized = new(StringComparer.Ordinal)
	{
		["/system resource print"] = MikroTikCaptures.SizedSystemResourcePrint,
		["/system resource print without-paging"] = MikroTikCaptures.SizedSystemResourcePrintWithoutPaging,
		["/ip firewall filter print"] = MikroTikCaptures.SizedIpFirewallFilterPrint,
		["/log print"] = MikroTikCaptures.SizedLogPrint,
	};

	// The commands whose reply is a capture as it is (apart from the prompt), captured at 24 x 80 with the options that turn colours off (not repeated at the sized login): the key is the command the capture echoes.
	private static readonly Dictionary<string, string> _canned = new(StringComparer.Ordinal)
	{
		["/system routerboard print"] = MikroTikCaptures.SystemRouterboardPrintOnVirtualRouter,
		["/system clock print"] = MikroTikCaptures.SystemClockPrint,
		["/system package print"] = MikroTikCaptures.SystemPackagePrint,
		["/system license print"] = MikroTikCaptures.SystemLicensePrint,
		["/interface ethernet print without-paging"] = MikroTikCaptures.InterfaceEthernetPrint,
		["/ip route print terse without-paging"] = MikroTikCaptures.IpRoutePrintTerse,
		["/ip route print detail without-paging"] = MikroTikCaptures.IpRoutePrintDetail,
		["/ip arp print without-paging"] = MikroTikCaptures.IpArpPrint,
		["/ip arp print terse without-paging"] = MikroTikCaptures.IpArpPrintTerse,
		["/ip neighbor print detail without-paging"] = MikroTikCaptures.IpNeighborPrintDetailEmpty,
		["/ip dhcp-server lease print without-paging"] = MikroTikCaptures.IpDhcpServerLeasePrintEmpty,
		["/ip firewall filter print all without-paging"] = MikroTikCaptures.IpFirewallFilterPrintEmpty,
		["/ip firewall nat print all without-paging"] = MikroTikCaptures.IpFirewallNatPrintEmpty,
		["/snmp community print without-paging"] = MikroTikCaptures.SnmpCommunityPrint,
		["/user print without-paging"] = MikroTikCaptures.UserPrint,
		["/user active print without-paging"] = MikroTikCaptures.UserActivePrint,
		["/log print detail without-paging"] = MikroTikCaptures.LogPrintDetail,
		["/ping 127.0.0.1 count=2"] = MikroTikCaptures.Ping,
		["/export terse"] = MikroTikCaptures.ExportTerse,
		["/export show-sensitive"] = MikroTikCaptures.ExportShowSensitive,
		["/export hide-sensitive"] = MikroTikCaptures.ExportHideSensitive,
		["/export compact"] = MikroTikCaptures.ExportCompact,
		["/ip address export verbose"] = MikroTikCaptures.IpAddressExportVerbose,
		[CAPTURED_ECHO_OF_UNKNOWN] = MikroTikCaptures.BadCommandName,
		["/interface print bogus"] = MikroTikCaptures.BadParameter,
	};

	private readonly List<string> _applied = [];

	private readonly List<string> _consumedAsArgument = [];

	private Action? _close;

	private string? _pendingCommand;

	private bool _atPager;

	private string _typedAhead = string.Empty;

	private bool _bridge;

	private bool _vlan;

	private bool _eoip;

	private bool _address;

	private bool _vlanDisabled;

	private bool _vlanWasDisabled;

	/// <summary>The terminal handling a login gets.</summary>
	internal enum TerminalStyle
	{
		/// <summary>The login name carried the options that fix the size of the terminal and switch colours and detection off: no pager, and the prompt is drawn once.</summary>
		Sized = 0,

		/// <summary>The login name carried no option: <c>print</c> pages by row, the typed line is echoed twice, and the prompt is drawn again with a padded copy of itself.</summary>
		Default = 1,
	}

	/// <summary>Initializes a new instance of the <see cref="MikroTikScript"/> class.</summary>
	/// <param name="identity">The system identity, which is shown in the prompt.</param>
	/// <param name="user">The login user.</param>
	/// <param name="terminal">The terminal handling of the login.</param>
	public MikroTikScript(string identity = "CHR", string user = "admin", TerminalStyle terminal = TerminalStyle.Sized)
	{
		Identity = identity;
		User = user;
		Terminal = terminal;
	}

	/// <summary>Gets the system identity; <c>/system identity set</c> changes it, and the prompt follows at once.</summary>
	public string Identity { get; private set; }

	/// <summary>Gets the login user.</summary>
	public string User { get; }

	/// <summary>Gets the terminal handling of the login.</summary>
	public TerminalStyle Terminal { get; }

	/// <summary>Gets whether a line feed is ignored, so that only a carriage return ends a line.</summary>
	/// <remarks>Seen with RouterOS 7.17: a line feed drew no new prompt. The default router takes either of the two for Enter, as 7.23.8 does.</remarks>
	public bool IgnoresLineFeed { get; init; }

	/// <summary>Gets whether the session holds a Safe Mode session.</summary>
	public bool InSafeMode { get; private set; }

	/// <summary>Gets whether the user logged out (the channel is closed).</summary>
	public bool LoggedOut { get; private set; }

	/// <summary>Gets whether the device waits at the pager prompt for a key.</summary>
	public bool AtPager => _atPager;

	/// <summary>Gets whether the device waits for the value of an argument a command did not carry (there is no command prompt then).</summary>
	public bool AwaitsArgument => _pendingCommand is not null;

	/// <summary>Gets how many times Ctrl-C reached the device.</summary>
	public int Interrupts { get; private set; }

	/// <summary>Gets the lines the device took as the value of an argument it asked for, in order.</summary>
	public IReadOnlyList<string> ConsumedAsArgument => _consumedAsArgument;

	/// <summary>Gets the commands that changed the device, in the order the device accepted them. Nothing is staged: a command is in the list as soon as it was accepted.</summary>
	public IReadOnlyList<string> Applied => _applied;

	/// <summary>Gets the canned output of commands, keyed by the full command; the device answers a command in this map with the lines and the prompt.</summary>
	public Dictionary<string, string[]> ShowOutputs { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the commands the device refuses with <c>bad command name</c>.</summary>
	public HashSet<string> RejectedConfig { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the current prompt: <c>[user@identity] &gt; </c>, or <c>[user@identity] &lt;SAFE&gt; </c> in Safe Mode.</summary>
	public string Prompt => $"[{User}@{Identity}] {(InSafeMode ? "<SAFE>" : ">")} ";

	/// <summary>Creates a transport that plays this device for one SSH session.</summary>
	/// <param name="time">The fake clock.</param>
	/// <returns>A transport positioned at the first prompt: the captured tail of a login with a password set, after the licence question was answered.</returns>
	public ScriptedDeviceTransport Attach(ManualTimeProvider time)
	{
		ArgumentNullException.ThrowIfNull(time);

		InSafeMode = false;
		LoggedOut = false;
		_pendingCommand = null;
		_atPager = false;
		_typedAhead = string.Empty;
		ScriptedDeviceTransport transport = new(time, Prompt)
		{
			Responder = Respond,
		};
		_close = transport.Close;

		// The licence question of a first login is not part of the contract, so the session starts at the end of a login that answered it.
		transport.Emit(Localize(Terminal == TerminalStyle.Default ? MikroTikCaptures.DefaultLoginWideBannerTail : MikroTikCaptures.SizedFirstLoginAfterLicenceAnswer));
		return transport;
	}

	private static IReadOnlyList<ScriptChunk> Say(string text) => [new ScriptChunk(text)];

	// A capture that starts with the command it echoes, played back for another command line: the echo is the only difference. A synthetic variant, labelled where it is used.
	private static string Reframe(string capture, string capturedCommand, string line)
	{
		if (!capture.StartsWith(capturedCommand, StringComparison.Ordinal))
		{
			throw new InvalidOperationException("A capture does not start with the command it is said to echo.");
		}

		return string.Equals(line, capturedCommand, StringComparison.Ordinal) ? capture : line + capture[capturedCommand.Length..];
	}

	// A capture with this script's user, identity and prompt.
	private string Localize(string capture, string capturedIdentity = "CHR")
	{
		string text = capture;
		if (InSafeMode)
		{
			// Synthetic: the replies that were captured in Safe Mode are the toggle and the disable of the VLAN; every other reply is the normal one with the prompt that Safe Mode shows.
			text = text.Replace("] > ", "] <SAFE> ", StringComparison.Ordinal);
		}

		return text.Replace($"[admin@{capturedIdentity}]", $"[{User}@{Identity}]", StringComparison.Ordinal);
	}

	private IReadOnlyList<ScriptChunk> Respond(string data)
	{
		if (IgnoresLineFeed)
		{
			data = data.Replace("\n", string.Empty, StringComparison.Ordinal);
			if (data.Length == 0)
			{
				return [];
			}
		}

		if (_atPager)
		{
			return AtPagerPrompt(data);
		}

		if (string.Equals(data, "\u0018", StringComparison.Ordinal))
		{
			return ToggleSafeMode();
		}

		if (string.Equals(data, "\u0003", StringComparison.Ordinal))
		{
			return Interrupt();
		}

		bool endsLine = data.Contains('\n', StringComparison.Ordinal) || data.Contains('\r', StringComparison.Ordinal);
		if (!endsLine)
		{
			// Keys typed without Enter: the device shows them, and they stay on the command line (a "q" sent when no pager was showing ends up here).
			if (_pendingCommand is null)
			{
				_typedAhead += data;
			}

			return Say(data);
		}

		string line = data.TrimEnd('\r', '\n');
		if (_pendingCommand is not null)
		{
			return AnswerQuestion(line);
		}

		if (_typedAhead.Length > 0)
		{
			string ahead = _typedAhead;
			_typedAhead = string.Empty;
			return TypedAheadLine(ahead, line);
		}

		return Line(line);
	}

	private IReadOnlyList<ScriptChunk> ToggleSafeMode()
	{
		// Captured: Ctrl-X takes a Safe Mode session, and Ctrl-X again releases it.
		InSafeMode = !InSafeMode;
		if (Terminal == TerminalStyle.Sized)
		{
			return Say(Localize(InSafeMode ? MikroTikCaptures.SizedSafeModeEnter : MikroTikCaptures.SizedSafeModeLeave));
		}

		// unverified: not captured at the default login; the captures taken at 24 x 80 with the empty password are played.
		return Say(Localize(InSafeMode ? MikroTikCaptures.SafeModeEnter : MikroTikCaptures.SafeModeLeave));
	}

	private IReadOnlyList<ScriptChunk> Interrupt()
	{
		Interrupts++;
		bool atQuestion = _pendingCommand is not null;
		_pendingCommand = null;

		// Captured at the sized login: Ctrl-C at the question of a missing argument ends the command with "Script Error: action cancelled" and the command prompt follows; Ctrl-C at the command prompt draws a
		// new prompt. unverified: not captured at the default login, where the same replies are played.
		return Say(Localize(atQuestion ? MikroTikCaptures.SizedCtrlCAtTheQuestion : MikroTikCaptures.SizedCtrlCAtThePrompt));
	}

	private IReadOnlyList<ScriptChunk> AnswerQuestion(string line)
	{
		// Captured: the line that follows is taken as the value of the argument, and the command ends in "Script Error: action cancelled". No command prompt is drawn until then.
		_consumedAsArgument.Add(line);
		_pendingCommand = null;
		if (line.Length == 0)
		{
			// Captured at the sized login: a bare Enter at the question ends the command the same way.
			return Say(Localize(MikroTikCaptures.SizedEnterAtTheQuestion));
		}

		// Synthetic: the captured answer was one particular line; the reply to another line differs in the echo only.
		return Say(Localize(Reframe(MikroTikCaptures.ScriptErrorActionCancelled, CAPTURED_ANSWER_TO_THE_QUESTION, line)));
	}

	private IReadOnlyList<ScriptChunk> AtPagerPrompt(string data)
	{
		if (data.StartsWith('q'))
		{
			_atPager = false;
			return Say(Localize(MikroTikCaptures.PagedRoutePrintDetailAfterQ));
		}

		// unverified: not captured. A key other than q is consumed by the pager and answered with nothing, so the pager prompt stays and the keys are lost, as the first characters of the next command were.
		return [];
	}

	private IReadOnlyList<ScriptChunk> TypedAheadLine(string ahead, string line)
	{
		// Captured once, for "q" typed at the command prompt and then "/system identity print": the characters stay in front of the line and RouterOS rejects the line at the column after them. Synthetic for
		// another line (the echo changes, the column is the length of the characters typed in front).
		string text = MikroTikCaptures.IdentityPrintAfterQAtPrompt;
		string capturedLine = "/system identity print";
		string echoed = string.Equals(line, capturedLine, StringComparison.Ordinal) ? text : text.Replace(capturedLine, line, StringComparison.Ordinal);
		return Say(Localize(echoed).Replace("(line 1 column 2)", $"(line 1 column {ahead.Length + 1})", StringComparison.Ordinal));
	}

	private IReadOnlyList<ScriptChunk> Line(string line)
	{
		if (line.Length == 0)
		{
			// unverified: not captured. A bare Enter at the command prompt (the one at the question is captured) is answered with a new prompt, the way Ctrl-C at the prompt was.
			return Say(Localize(MikroTikCaptures.SizedCtrlCAtThePrompt));
		}

		if (string.Equals(line, "/quit", StringComparison.Ordinal))
		{
			// unverified: the reply to /quit was observed but is not stored as a capture; only the close of the connection is relied on.
			LoggedOut = true;
			_close?.Invoke();
			return Say(line + "\r\ninterrupted\r\n");
		}

		if (ShowOutputs.TryGetValue(line, out string[]? output))
		{
			return Say(Frame(line, output));
		}

		if (RejectedConfig.Contains(line))
		{
			return Say(Localize(Unknown(line)));
		}

		return Command(line);
	}

	// Text in the framing the device uses: the echo, the lines of the output, and the prompt. Synthetic: the lines are the caller's; the framing is that of the identity print, and, with no line, that of the
	// read of an interface the device does not have (the blank line and the prompt).
	private string Frame(string line, string[] output) =>
		line + "\r\n" + (output.Length == 0 ? "\r\r\n" : "\r" + string.Join("\r\n", output) + "\r\r\n") + "\r\r\r\u001b[9999B" + Prompt;

	private IReadOnlyList<ScriptChunk> Command(string line)
	{
		if (line.StartsWith(IDENTITY_SET, StringComparison.Ordinal))
		{
			return SetIdentity(line);
		}

		if (string.Equals(line, "/system identity print", StringComparison.Ordinal))
		{
			return Say(Localize(Terminal == TerminalStyle.Default ? MikroTikCaptures.DefaultLoginWideIdentityPrint : MikroTikCaptures.SizedSystemIdentityPrint).Replace(CAPTURED_IDENTITY_FIELD, $"name: {Identity}", StringComparison.Ordinal));
		}

		if (string.Equals(line, PAGED_COMMAND, StringComparison.Ordinal))
		{
			return PagedRoutes();
		}

		if (string.Equals(line, "/export", StringComparison.Ordinal))
		{
			return Export();
		}

		if (_sized.TryGetValue(line, out string? sized))
		{
			// unverified: not captured at the default login; the capture of the sized login is played there.
			return Say(Localize(sized));
		}

		if (line.StartsWith("/interface print", StringComparison.Ordinal))
		{
			return InterfacePrint(line);
		}

		if (line.StartsWith("/interface disable ", StringComparison.Ordinal) || line.StartsWith("/interface enable ", StringComparison.Ordinal))
		{
			return ChangeInterface(line);
		}

		if (line.StartsWith("/interface bridge add ", StringComparison.Ordinal) || line.StartsWith("/interface vlan add ", StringComparison.Ordinal) || line.StartsWith("/interface eoip add ", StringComparison.Ordinal) || line.StartsWith("/ip address add ", StringComparison.Ordinal))
		{
			return Add(line);
		}

		if (string.Equals(line, "/ip address print without-paging", StringComparison.Ordinal))
		{
			return Say(Localize(_address ? MikroTikCaptures.IpAddressPrintWithLabAddress : MikroTikCaptures.IpAddressPrint));
		}

		if (_canned.TryGetValue(line, out string? capture))
		{
			return Say(Localize(capture));
		}

		return Say(Localize(Unknown(line)));
	}

	private IReadOnlyList<ScriptChunk> Add(string line)
	{
		if (string.Equals(line, LAB_BRIDGE_ADD, StringComparison.Ordinal))
		{
			if (_bridge)
			{
				// Captured at the sized login: a bridge whose name is taken is a "failure:" line.
				return Say(Localize(MikroTikCaptures.SizedFailureAlreadyHave));
			}

			_bridge = true;
			return Accept(line, Terminal == TerminalStyle.Default ? MikroTikCaptures.InterfaceBridgeAdd : MikroTikCaptures.SizedInterfaceBridgeAdd);
		}

		if (string.Equals(line, LAB_VLAN_ADD, StringComparison.Ordinal))
		{
			_vlan = true;
			return Accept(line, Terminal == TerminalStyle.Default ? MikroTikCaptures.InterfaceVlanAdd : MikroTikCaptures.SizedInterfaceVlanAdd);
		}

		if (string.Equals(line, LAB_EOIP_ADD, StringComparison.Ordinal))
		{
			_eoip = true;

			// Captured at 80 columns, where the echo of this command wraps; the sized terminal of 511 columns does not wrap it.
			return Accept(line, Terminal == TerminalStyle.Default ? MikroTikCaptures.InterfaceEoipAdd : MikroTikCaptures.SizedInterfaceEoipAdd);
		}

		if (string.Equals(line, CAPTURED_ADDRESS_WITHOUT_INTERFACE, StringComparison.Ordinal))
		{
			// Captured: the device asks for the missing argument and waits on the same line, with no command prompt.
			_pendingCommand = line;
			return Say(Localize(MikroTikCaptures.SizedMissingArgumentQuestion));
		}

		if (string.Equals(line, CAPTURED_LAB_ADDRESS, StringComparison.Ordinal))
		{
			_address = true;
			return Accept(line, MikroTikCaptures.IpAddressAdd);
		}

		if (string.Equals(line, CAPTURED_INVALID_ADDRESS, StringComparison.Ordinal))
		{
			if (!_bridge)
			{
				throw new InvalidOperationException("The reply to this address when the bridge it names is absent was not captured: the bridge was there.");
			}

			return Say(Localize(MikroTikCaptures.SizedInvalidValueForArgument));
		}

		string? named = ArgumentValue(line, "interface=");
		if (named is not null && !PresentInterfaces().Contains(named))
		{
			// Captured for two lines; synthetic for another line that names an interface the device does not have (the echo differs, the text of the error does not).
			return line.StartsWith("/ip address add ", StringComparison.Ordinal)
				? Say(Localize(Reframe(MikroTikCaptures.SizedInputDoesNotMatchAddress, CAPTURED_INPUT_DOES_NOT_MATCH_ADDRESS, line)))
				: Say(Localize(Reframe(MikroTikCaptures.SizedInputDoesNotMatchVlan, CAPTURED_INPUT_DOES_NOT_MATCH_VLAN, line)));
		}

		throw new InvalidOperationException("The reply to this add command was not captured.");
	}

	private static string? ArgumentValue(string line, string key)
	{
		int start = line.IndexOf(key, StringComparison.Ordinal);
		if (start < 0)
		{
			return null;
		}

		string rest = line[(start + key.Length)..];
		int end = rest.IndexOf(' ', StringComparison.Ordinal);
		return end < 0 ? rest : rest[..end];
	}

	private IReadOnlyList<ScriptChunk> Accept(string line, string capture)
	{
		_applied.Add(line);
		return Say(Localize(capture));
	}

	private IReadOnlyList<ScriptChunk> SetIdentity(string line)
	{
		// Captured at the sized login for name=CHR and for name="my router" (the prompt shows the name with its space); synthetic for another name: the echo and the name in the prompt change.
		string argument = line[IDENTITY_SET.Length..];
		Identity = argument.Length >= 2 && argument[0] == '"' && argument[^1] == '"' ? argument[1..^1] : argument;
		_applied.Add(line);
		return Terminal == TerminalStyle.Default
			? Say(Localize(Reframe(MikroTikCaptures.IdentitySet, CAPTURED_IDENTITY_SET, line), "lab1"))
			: Say(Localize(Reframe(MikroTikCaptures.SizedIdentitySetBack, CAPTURED_IDENTITY_SET_SIZED, line)));
	}

	private IReadOnlyList<ScriptChunk> PagedRoutes()
	{
		if (Terminal == TerminalStyle.Default)
		{
			// Captured: at the default terminal the output stops at the pager prompt after 24 rows and the device waits for a key. unverified: not captured at the wide terminal of the default login.
			_atPager = true;
			return Say(Localize(MikroTikCaptures.PagedRoutePrintDetail));
		}

		// Captured at the sized login: no pager.
		return Say(Localize(MikroTikCaptures.SizedIpRoutePrintDetail));
	}

	private IReadOnlyList<ScriptChunk> Export()
	{
		if (Terminal == TerminalStyle.Default)
		{
			// Captured at the default terminal: a short export does not page at 24 rows, and the prompt is drawn again padded.
			return Say(Localize(MikroTikCaptures.PagedExportToPagerPrompt));
		}

		if (_bridge && _vlan && _eoip && !_vlanDisabled && !_address && string.Equals(Identity, "CHR", StringComparison.Ordinal))
		{
			return Say(Localize(MikroTikCaptures.SizedExport));
		}

		if (!_bridge && !_vlan && !_eoip && !_address && string.Equals(Identity, "CHR", StringComparison.Ordinal))
		{
			// unverified: not captured at the sized login; the export of the fresh router at 24 x 80 is played.
			return Say(Localize(MikroTikCaptures.Export));
		}

		throw new InvalidOperationException("The export of a router in this state was not captured: only the fresh router and the router with the three lab interfaces were.");
	}

	private HashSet<string> PresentInterfaces()
	{
		HashSet<string> present = new(StringComparer.Ordinal) { "ether1", "lo" };
		if (_bridge)
		{
			present.Add("br-lab");
		}

		if (_vlan)
		{
			present.Add(LAB_VLAN);
		}

		if (_eoip)
		{
			present.Add("eoip-lab");
		}

		return present;
	}

	private IReadOnlyList<ScriptChunk> InterfacePrint(string line)
	{
		if (line.StartsWith(WHERE_TERSE, StringComparison.Ordinal))
		{
			return InterfacePrintWhere(line, line[WHERE_TERSE.Length..]);
		}

		if (line.StartsWith(WHERE_TABLE, StringComparison.Ordinal))
		{
			string name = line[WHERE_TABLE.Length..];
			if (string.Equals(name, LAB_VLAN, StringComparison.Ordinal) && _vlan && _vlanDisabled)
			{
				return Say(Localize(MikroTikCaptures.SizedInterfacePrintWhereVlanDisabled));
			}

			throw new InvalidOperationException("The table form of a read that names an interface was captured for the disabled VLAN only.");
		}

		if (string.Equals(line, "/interface print bogus", StringComparison.Ordinal))
		{
			// Captured: an unknown parameter is rejected whatever the interface table holds.
			return Say(Localize(MikroTikCaptures.BadParameter));
		}

		bool lab = _bridge && _vlan && _eoip;
		bool plain = !_bridge && !_vlan && !_eoip;
		if (!lab && !plain)
		{
			throw new InvalidOperationException("The interface table of a router with some of the three lab interfaces was not captured.");
		}

		bool sized = Terminal == TerminalStyle.Sized;
		string? capture = line switch
		{
			"/interface print without-paging" => plain ? MikroTikCaptures.InterfacePrint : _vlanDisabled ? MikroTikCaptures.InterfacePrintAfterDisable : MikroTikCaptures.InterfacePrintWithLabInterfaces,
			"/interface print terse without-paging" => TerseTable(plain, sized),
			"/interface print detail without-paging" when plain => MikroTikCaptures.InterfacePrintDetail,
			"/interface print brief without-paging" when plain => MikroTikCaptures.InterfacePrintBrief,
			"/interface print bogus" => MikroTikCaptures.BadParameter,
			_ => null,
		};

		if (capture is null)
		{
			throw new InvalidOperationException("This form of /interface print was not captured for the current interface table.");
		}

		// unverified: the table after the VLAN was disabled or enabled again was captured at 24 x 80 (terse and table form) and, for the enabled VLAN, at the wide default login; the sized login captured the lists of
		// one interface (the where forms) for those states. The table form after the VLAN was enabled again was not captured, and reuses the table before it was disabled.
		return Say(Localize(capture));
	}

	private string TerseTable(bool plain, bool sized)
	{
		if (plain)
		{
			return sized ? MikroTikCaptures.SizedInterfacePrintTerse : MikroTikCaptures.InterfacePrintTerse;
		}

		if (_vlanDisabled)
		{
			return MikroTikCaptures.InterfacePrintTerseAfterDisable;
		}

		if (_vlanWasDisabled)
		{
			return sized ? MikroTikCaptures.InterfacePrintTerseAfterEnable : MikroTikCaptures.DefaultLoginWideInterfacePrintTerse;
		}

		return sized ? MikroTikCaptures.SizedInterfacePrintTerseWithLabInterfaces : MikroTikCaptures.InterfacePrintTerseWithLabInterfaces;
	}

	// The list of one interface: one line, whose flags column is as wide as its own flags (no padding for another item), and for a name the device does not have no line at all and no error.
	private IReadOnlyList<ScriptChunk> InterfacePrintWhere(string line, string name)
	{
		if (!PresentInterfaces().Contains(name))
		{
			// Captured for the name "nosuch": a blank line and the prompt. Synthetic for another name (the echo differs, the reply does not).
			return Say(Localize(Reframe(MikroTikCaptures.SizedInterfacePrintTerseWhereNoSuchItem, CAPTURED_WHERE_NO_SUCH_ITEM, line)));
		}

		string? capture = name switch
		{
			"ether1" => MikroTikCaptures.SizedInterfacePrintTerseWhereEther1,
			"eoip-lab" => MikroTikCaptures.SizedInterfacePrintTerseWhereEoip,
			LAB_VLAN => _vlanDisabled ? MikroTikCaptures.SizedInterfacePrintTerseWhereVlanDisabled : _vlanWasDisabled ? MikroTikCaptures.SizedInterfacePrintTerseWhereVlanEnabled : MikroTikCaptures.SizedInterfacePrintTerseWhereVlan,
			_ => null,
		};

		return capture is null
			? throw new InvalidOperationException("The list of this one interface was not captured: only ether1, eoip-lab and vlan-lab were.")
			: Say(Localize(capture));
	}

	private IReadOnlyList<ScriptChunk> ChangeInterface(string line)
	{
		bool disable = line.StartsWith("/interface disable ", StringComparison.Ordinal);
		string name = line[(disable ? "/interface disable ".Length : "/interface enable ".Length)..].Trim();
		if (!PresentInterfaces().Contains(name))
		{
			// Captured at the sized login for "nosuch", for disable and for enable. Synthetic for another name (the echo differs, the reply does not).
			return disable
				? Say(Localize(Reframe(Terminal == TerminalStyle.Default ? MikroTikCaptures.InterfaceDisableNoSuchItem : MikroTikCaptures.SizedInterfaceDisableNoSuchItem, Terminal == TerminalStyle.Default ? CAPTURED_NO_SUCH_ITEM_COMMAND : CAPTURED_DISABLE_NO_SUCH_ITEM_COMMAND_SIZED, line)))
				: Say(Localize(Reframe(MikroTikCaptures.SizedInterfaceEnableNoSuchItem, CAPTURED_ENABLE_NO_SUCH_ITEM_COMMAND, line)));
		}

		if (!string.Equals(name, LAB_VLAN, StringComparison.Ordinal))
		{
			throw new InvalidOperationException("The reply to disabling or enabling this interface was not captured: only the VLAN was.");
		}

		_vlanDisabled = disable;
		_vlanWasDisabled |= disable;
		if (Terminal == TerminalStyle.Default)
		{
			// Captured at the wide default login for the disable; the enable was captured at 24 x 80 only.
			return Accept(line, disable ? MikroTikCaptures.DefaultLoginWideInterfaceDisable : MikroTikCaptures.InterfaceEnableVlan);
		}

		if (InSafeMode && disable)
		{
			// Captured: the disable of the VLAN in Safe Mode (the prompt shows <SAFE>, with no ESC [ c after it).
			_applied.Add(line);
			return Say(Localize(MikroTikCaptures.SizedSafeModeInterfaceDisable));
		}

		return Accept(line, disable ? MikroTikCaptures.SizedInterfaceDisableVlan : MikroTikCaptures.SizedInterfaceEnableVlan);
	}

	// Synthetic: the captured "bad command name", for another command. The word is the first word of the line, and the column is where it starts (the slash of a menu path counts).
	private static string Unknown(string line)
	{
		string[] words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		string first = words.Length == 0 ? line : words[0];
		bool menu = first.StartsWith('/');
		string word = menu ? first[1..] : first;
		string text = MikroTikCaptures.BadCommandName.Replace(CAPTURED_UNKNOWN_ERROR, $"bad command name {word} (line 1 column {(menu ? 2 : 1)})", StringComparison.Ordinal);
		return line + text[CAPTURED_ECHO_OF_UNKNOWN.Length..];
	}
}
