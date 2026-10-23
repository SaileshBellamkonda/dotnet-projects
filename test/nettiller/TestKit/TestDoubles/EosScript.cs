// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.TestDoubles;

/// <summary>
/// A small Arista EOS CLI simulator for <see cref="ScriptedDeviceTransport"/>: user, privileged, and configuration modes,
/// named configuration sessions (<c>configure session</c>, which print <c>host(s1)#</c> outside of the session),
/// the optional enable password, the paging and width messages, saving, and canned <c>show</c> output.
/// </summary>
/// <remarks>
/// <para>
/// The script plays the documented EOS dialogue: every command is echoed with <c>\r\n</c>, output lines end with
/// <c>\r\n</c>, and the prompt follows without a trailing newline. <c>terminal width 511</c> answers
/// <c>Width set to 511 characters</c> and <c>terminal length 0</c> answers <c>Pagination disabled.</c>.
/// </para>
/// <para>
/// Lines entered in a configuration session are pending (<see cref="SessionLines"/>), not applied: <c>commit</c> applies them and
/// leaves the session, <c>abort</c> discards them, and <c>end</c> (or <c>exit</c>) leaves the session with its lines still pending, so the
/// exec prompt shows <c>host(s1)#</c> until one of the two ends it. <see cref="AppliedConfig"/> lists only what reached the running configuration.
/// </para>
/// </remarks>
/// <param name="hostname">The device host name.</param>
/// <param name="enableSecret">The enable password; <see langword="null"/> when <c>enable</c> needs none.</param>
/// <param name="startPrivileged">Whether the login lands in privileged mode.</param>
internal sealed class EosScript(string hostname = "arista1", string? enableSecret = "s3cret", bool startPrivileged = false)
{
	private const string SESSION_MODE_PREFIX = "s-";

	private readonly string? _enableSecret = enableSecret;

	private readonly List<string> _applied = [];

	private readonly Dictionary<string, List<string>> _sessionLines = new(StringComparer.Ordinal);

	private Action? _close;

	private bool _awaitingPassword;

	private string? _configSubMode;

	private string? _configSession;

	/// <summary>Gets the host name.</summary>
	public string Hostname { get; } = hostname;

	/// <summary>Gets whether the session is in privileged mode.</summary>
	public bool Privileged { get; private set; } = startPrivileged;

	/// <summary>Gets whether the session is in configuration mode (including a configuration session).</summary>
	public bool InConfig { get; private set; }

	/// <summary>Gets the name of the configuration session that is pending (entered and left, not yet committed or aborted), or <see langword="null"/>.</summary>
	public string? PendingSession { get; private set; }

	/// <summary>Gets whether the user logged out (the channel is closed).</summary>
	public bool LoggedOut { get; private set; }

	/// <summary>Gets how many times the configuration was saved.</summary>
	public int SaveCount { get; private set; }

	/// <summary>Gets or sets whether <c>terminal width</c> prints nothing (older EOS releases).</summary>
	public bool SilentTerminalWidth { get; set; }

	/// <summary>Gets the canned output of <c>show</c> commands, keyed by the full command.</summary>
	public Dictionary<string, string[]> ShowOutputs { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the configuration commands that reached the running configuration, in order (the lines of a configuration session count once it is committed).</summary>
	public IReadOnlyList<string> AppliedConfig => _applied;

	/// <summary>Gets the lines a configuration session holds that were neither committed nor aborted.</summary>
	/// <param name="name">The session name.</param>
	/// <returns>The pending lines, in order; empty when the session is unknown or has no lines.</returns>
	public IReadOnlyList<string> SessionLines(string name) => _sessionLines.TryGetValue(name, out List<string>? lines) ? [.. lines] : [];

	/// <summary>Gets the configuration commands the device rejects with an invalid-input error.</summary>
	public HashSet<string> RejectedConfig { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the current prompt.</summary>
	public string Prompt
	{
		get
		{
			if (InConfig)
			{
				string mode = _configSession is null
					? "config"
					: $"config-{SESSION_MODE_PREFIX}{_configSession}";
				return _configSubMode is null ? $"{Hostname}({mode})#" : $"{Hostname}({mode}-{_configSubMode})#";
			}

			if (Privileged)
			{
				return PendingSession is null ? $"{Hostname}#" : $"{Hostname}({PendingSession})#";
			}

			return $"{Hostname}>";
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
		transport.Emit("\r\n" + Prompt);
		return transport;
	}

	private static IReadOnlyList<ScriptChunk> Say(string text) => [new ScriptChunk(text)];

	private IReadOnlyList<ScriptChunk> Respond(string data)
	{
		string line = data.TrimEnd('\r', '\n');
		string echo = line + "\r\n";
		const string INVALID = "% Invalid input\r\n";

		if (_awaitingPassword)
		{
			_awaitingPassword = false;
			if (string.Equals(line, _enableSecret, StringComparison.Ordinal))
			{
				Privileged = true;
				return Say("\r\n" + Prompt);
			}

			return Say("\r\n% Bad secret\r\n" + Prompt);
		}

		if (line.Length == 0)
		{
			return Say("\r\n" + Prompt);
		}

		if (InConfig)
		{
			return RespondInConfig(line, echo, INVALID);
		}

		if (line.StartsWith("configure session ", StringComparison.Ordinal))
		{
			return Privileged ? EnterSession(line["configure session ".Length..], echo) : Say(echo + INVALID + Prompt);
		}

		switch (line)
		{
			case "terminal width 511":
				return Say(echo + (SilentTerminalWidth ? string.Empty : "Width set to 511 characters\r\n") + Prompt);

			case "terminal length 0":
				return Say(echo + "Pagination disabled.\r\n" + Prompt);

			case "enable":
				if (!Privileged)
				{
					if (_enableSecret is null)
					{
						Privileged = true;
						return Say(echo + Prompt);
					}

					_awaitingPassword = true;
					return Say(echo + "Password: ");
				}

				return Say(echo + Prompt);

			case "disable":
				Privileged = false;
				return Say(echo + Prompt);

			case "configure terminal":
			case "configure":
				if (!Privileged)
				{
					return Say(echo + INVALID + Prompt);
				}

				InConfig = true;
				_configSubMode = null;
				return Say(echo + Prompt);

			case "copy running-config startup-config":
				if (!Privileged)
				{
					return Say(echo + INVALID + Prompt);
				}

				SaveCount++;
				return Say(echo + "Copy completed successfully.\r\n" + Prompt);

			case "exit":
			case "logout":
				LoggedOut = true;
				_close?.Invoke();
				return Say(echo);

			default:
				if (ShowOutputs.TryGetValue(line, out string[]? output))
				{
					return Say(echo + string.Concat(output.Select(static text => text + "\r\n")) + Prompt);
				}

				return Say(echo + INVALID + Prompt);
		}
	}

	private IReadOnlyList<ScriptChunk> EnterSession(string name, string echo)
	{
		InConfig = true;
		_configSession = name;
		_configSubMode = null;
		_sessionLines.TryAdd(name, []);
		return Say(echo + Prompt);
	}

	private IReadOnlyList<ScriptChunk> RespondInConfig(string line, string echo, string invalid)
	{
		switch (line)
		{
			case "end":
			case "exit" when _configSubMode is null:
				return LeaveConfig(echo);

			case "exit":
				_configSubMode = null;
				return Say(echo + Prompt);

			case "abort" when _configSession is not null:
				_sessionLines.Remove(_configSession);
				EndSession();
				return Say(echo + Prompt);

			case "commit" when _configSession is not null:
				_applied.AddRange(_sessionLines[_configSession]);
				_sessionLines.Remove(_configSession);
				EndSession();
				return Say(echo + Prompt);

			case "commit":
			case "abort":
				return Say(echo + invalid + Prompt);
		}

		if (RejectedConfig.Contains(line))
		{
			return Say(echo + invalid + Prompt);
		}

		if (line.StartsWith("interface ", StringComparison.Ordinal))
		{
			_configSubMode = "if-" + line["interface ".Length..].Replace("Ethernet", "Et", StringComparison.Ordinal);
		}

		(_configSession is null ? _applied : _sessionLines[_configSession]).Add(line);
		return Say(echo + Prompt);
	}

	private IReadOnlyList<ScriptChunk> LeaveConfig(string echo)
	{
		InConfig = false;
		_configSubMode = null;

		// Leaving a configuration session keeps it pending: the exec prompt then shows its name. Leaving the plain configuration mode changes nothing about a session that is pending.
		if (_configSession is not null)
		{
			PendingSession = _configSession;
		}

		_configSession = null;
		return Say(echo + Prompt);
	}

	// A committed or aborted session is gone, and the exec prompt no longer shows it when it was the pending one.
	private void EndSession()
	{
		if (string.Equals(PendingSession, _configSession, StringComparison.Ordinal))
		{
			PendingSession = null;
		}

		InConfig = false;
		_configSession = null;
		_configSubMode = null;
	}
}
