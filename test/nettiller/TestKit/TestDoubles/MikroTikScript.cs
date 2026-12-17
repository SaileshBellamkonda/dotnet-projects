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
internal sealed partial class MikroTikScript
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
}
