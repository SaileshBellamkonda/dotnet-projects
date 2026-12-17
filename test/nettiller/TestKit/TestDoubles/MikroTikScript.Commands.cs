// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.TestDoubles;

internal sealed partial class MikroTikScript
{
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
