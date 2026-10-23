// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.TestDoubles;

/// <summary>
/// A small FRRouting <c>vtysh</c> simulator for <see cref="ScriptedDeviceTransport"/>: the login banner with its complaint before the first prompt, one
/// (privileged) mode plus configuration mode, <c>terminal length 0</c>, saving, and canned <c>show</c> output.
/// </summary>
/// <remarks>
/// <para>
/// Transcripts reproduce a captured <c>vtysh</c> (FRR 10.7.1, image <c>quay.io/frrouting/frr:containerlab-10.7.1</c>, 2026-10-09): every command is echoed with
/// <c>\r\n</c>, output lines end with <c>\r\n</c>, and the prompt follows without a newline but with a trailing space (<c>n1# </c>, <c>n1(config)# </c>,
/// <c>n1(config-if)# </c>). The prompt is never abbreviated. <c>terminal width</c> is rejected (<c>% Unknown command: terminal width 511</c>), like every other
/// unknown line, and entering an interface that already holds configuration prints the harmless <c>% Configuration applied with notes:</c> note before the prompt.
/// </para>
/// <para>
/// It is shaped like <see cref="CiscoIosScript"/> (same members and conventions) and shares no code with it.
/// </para>
/// </remarks>
/// <param name="hostname">The device host name (the node name in a containerlab topology).</param>
internal sealed class FrrScript(string hostname = "n1")
{
	/// <summary>The login text up to (excluding) the first prompt: the image banner, then the vtysh.conf complaint and the version greeting. The banner holds a <c>&gt;</c> on purpose.</summary>
	internal const string BANNER =
		"\r\n"
		+ "  FRRouting -- containerlab image\r\n"
		+ "\r\n"
		+ "  ssh root@<node>       a Linux shell\r\n"
		+ "  ssh admin@<node>      vtysh, the routing CLI\r\n"
		+ "  docker logs <node>    FRR's log, when frr.conf\r\n"
		+ "                        has \"log stdout\"\r\n"
		+ "\r\n"
		+ "% Can't open configuration file /etc/frr/vtysh.conf due to 'No such file or directory'.\r\n"
		+ "Configuration file[/etc/frr/frr.conf] processing failure: 11\r\n"
		+ "\r\n"
		+ "Hello, this is FRRouting (version 10.7.1_git).\r\n"
		+ "Copyright 1996-2005 Kunihiro Ishiguro, et al.\r\n"
		+ "\r\n";

	/// <summary>The note vtysh prints when a configured interface is entered again.</summary>
	internal const string APPLIED_WITH_NOTES = "% Configuration applied with notes:\r\nNo changes found to be committed!\r\n";

	/// <summary>The text of <c>write memory</c>.</summary>
	internal const string WRITE_MEMORY_OUTPUT =
		"Note: this version of vtysh never writes vtysh.conf\r\n"
		+ "Building Configuration...\r\n"
		+ "Configuration saved to /etc/frr//mgmtd.conf\r\n"
		+ "Configuration saved to /etc/frr/zebra.conf\r\n"
		+ "Configuration saved to /etc/frr/staticd.conf\r\n";

	private readonly List<string> _applied = [];

	private readonly HashSet<string> _configuredInterfaces = new(StringComparer.Ordinal);

	private Action? _close;

	private string? _currentInterface;

	private string? _configSubMode;

	/// <summary>Gets the host name.</summary>
	public string Hostname { get; } = hostname;

	/// <summary>Gets whether the session is in configuration mode.</summary>
	public bool InConfig { get; private set; }

	/// <summary>Gets whether the user logged out (the channel is closed).</summary>
	public bool LoggedOut { get; private set; }

	/// <summary>Gets how many times the configuration was saved.</summary>
	public int SaveCount { get; private set; }

	/// <summary>Gets the canned output of <c>show</c> commands, keyed by the full command.</summary>
	public Dictionary<string, string[]> ShowOutputs { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the configuration commands the device accepted, in order.</summary>
	public IReadOnlyList<string> AppliedConfig => _applied;

	/// <summary>Gets the configuration commands the device rejects with an unknown-command error.</summary>
	public HashSet<string> RejectedConfig { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the current prompt, which ends with a space.</summary>
	public string Prompt
	{
		get
		{
			if (InConfig)
			{
				return _configSubMode is null ? $"{Hostname}(config)# " : $"{Hostname}(config-{_configSubMode})# ";
			}

			return $"{Hostname}# ";
		}
	}

	/// <summary>Creates a transport that plays this device.</summary>
	/// <param name="time">The fake clock.</param>
	/// <returns>A transport positioned at the login banner and prompt.</returns>
	public ScriptedDeviceTransport Attach(ManualTimeProvider time)
	{
		ArgumentNullException.ThrowIfNull(time);

		ScriptedDeviceTransport transport = new(time, Prompt)
		{
			Responder = Respond,
		};
		_close = transport.Close;
		transport.Emit(BANNER + Prompt);
		return transport;
	}

	private static IReadOnlyList<ScriptChunk> Say(string text) => [new ScriptChunk(text)];

	private IReadOnlyList<ScriptChunk> Respond(string data)
	{
		string line = data.TrimEnd('\r', '\n');
		string echo = line + "\r\n";
		string unknown = $"% Unknown command: {line}\r\n";

		if (line.Length == 0)
		{
			return Say("\r\n" + Prompt);
		}

		if (InConfig)
		{
			return RespondInConfig(line, echo, unknown);
		}

		switch (line)
		{
			case "terminal length 0":
				return Say(echo + Prompt);

			case "configure terminal":
				InConfig = true;
				_configSubMode = null;
				_currentInterface = null;
				return Say(echo + Prompt);

			case "write memory":
				SaveCount++;
				return Say(echo + WRITE_MEMORY_OUTPUT + Prompt);

			case "exit":
			case "logout":
			case "quit":
				LoggedOut = true;
				_close?.Invoke();
				return Say(echo);

			default:
				if (ShowOutputs.TryGetValue(line, out string[]? output))
				{
					return Say(echo + string.Concat(output.Select(static text => text + "\r\n")) + Prompt);
				}

				return Say(echo + unknown + Prompt);
		}
	}

	private IReadOnlyList<ScriptChunk> RespondInConfig(string line, string echo, string unknown)
	{
		switch (line)
		{
			case "end":
				InConfig = false;
				_configSubMode = null;
				_currentInterface = null;
				return Say(echo + Prompt);

			case "exit":
				if (_configSubMode is not null)
				{
					_configSubMode = null;
					_currentInterface = null;
				}
				else
				{
					InConfig = false;
				}

				return Say(echo + Prompt);
		}

		if (RejectedConfig.Contains(line))
		{
			return Say(echo + unknown + Prompt);
		}

		if (line.StartsWith("interface ", StringComparison.Ordinal))
		{
			string name = line["interface ".Length..];
			_applied.Add(line);
			_configSubMode = "if";
			_currentInterface = name;

			// An interface that already holds configuration prints a note first (captured: re-entering "interface eth1" after "shutdown").
			return Say(echo + (_configuredInterfaces.Contains(name) ? APPLIED_WITH_NOTES : string.Empty) + Prompt);
		}

		if (_currentInterface is not null)
		{
			_ = _configuredInterfaces.Add(_currentInterface);
		}

		_applied.Add(line);
		return Say(echo + Prompt);
	}
}
