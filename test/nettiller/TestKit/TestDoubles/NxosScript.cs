// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.TestDoubles;

/// <summary>
/// A small Cisco NX-OS CLI simulator for <see cref="ScriptedDeviceTransport"/>: user and privileged exec modes (the
/// enable exchange exists on switches that use <c>feature privilege</c>), configuration mode with sub-modes, paging and
/// width commands, saving with a progress bar, and canned <c>show</c> output.
/// </summary>
/// <remarks>
/// The script plays the documented NX-OS dialogue: every command is echoed with <c>\r\n</c>, output lines end with
/// <c>\r\n</c> (canned lines may contain the odd <c>\r\r\n\r</c> sequences NX-OS produces), and the prompt follows without
/// a trailing newline. The host name is never abbreviated in configuration mode.
/// </remarks>
/// <param name="hostname">The device host name.</param>
/// <param name="enableSecret">The enable password.</param>
/// <param name="startPrivileged">Whether the login lands in privileged mode.</param>
internal sealed class NxosScript(string hostname = "switch", string? enableSecret = "s3cret", bool startPrivileged = false)
{
	private readonly string? _enableSecret = enableSecret;

	private readonly List<string> _applied = [];

	private Action? _close;

	private bool _awaitingPassword;

	private string? _configSubMode;

	/// <summary>Gets the host name.</summary>
	public string Hostname { get; } = hostname;

	/// <summary>Gets whether the session is in privileged mode.</summary>
	public bool Privileged { get; private set; } = startPrivileged;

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

	/// <summary>Gets the configuration commands the device rejects with an invalid-command error.</summary>
	public HashSet<string> RejectedConfig { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the current prompt.</summary>
	public string Prompt
	{
		get
		{
			if (InConfig)
			{
				return _configSubMode is null ? $"{Hostname}(config)#" : $"{Hostname}(config-{_configSubMode})#";
			}

			return Privileged ? $"{Hostname}#" : $"{Hostname}>";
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
		transport.Emit("\r\nUser Access Verification\r\n\r\n" + Prompt);
		return transport;
	}

	private static IReadOnlyList<ScriptChunk> Say(string text) => [new ScriptChunk(text)];

	private IReadOnlyList<ScriptChunk> Respond(string data)
	{
		string line = data.TrimEnd('\r', '\n');
		string echo = line + "\r\n";
		const string INVALID = "% Invalid command at '^' marker.\r\n";

		if (_awaitingPassword)
		{
			_awaitingPassword = false;
			if (string.Equals(line, _enableSecret, StringComparison.Ordinal))
			{
				Privileged = true;
				return Say("\r\n" + Prompt);
			}

			return Say("\r\nAuthentication failed\r\n" + Prompt);
		}

		if (line.Length == 0)
		{
			return Say("\r\n" + Prompt);
		}

		if (InConfig)
		{
			return RespondInConfig(line, echo, INVALID);
		}

		switch (line)
		{
			case "terminal width 511":
			case "terminal length 0":
				return Say(echo + Prompt);

			case "enable":
				if (!Privileged)
				{
					_awaitingPassword = true;
					return Say(echo + "Password: ");
				}

				return Say(echo + Prompt);

			case "disable":
				Privileged = false;
				return Say(echo + Prompt);

			case "configure terminal":
				if (!Privileged)
				{
					return Say(echo + INVALID + Prompt);
				}

				InConfig = true;
				_configSubMode = null;
				return Say(echo + "Enter configuration commands, one per line. End with CNTL/Z.\r\n" + Prompt);

			case "copy running-config startup-config":
				if (!Privileged)
				{
					return Say(echo + INVALID + Prompt);
				}

				SaveCount++;
				return Say(echo + "[########################################] 100%\r\nCopy complete, now saving to disk (please wait)...\r\nCopy complete.\r\n" + Prompt);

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

	private IReadOnlyList<ScriptChunk> RespondInConfig(string line, string echo, string invalid)
	{
		switch (line)
		{
			case "end":
				InConfig = false;
				_configSubMode = null;
				return Say(echo + Prompt);

			case "exit":
				if (_configSubMode is not null)
				{
					_configSubMode = null;
				}
				else
				{
					InConfig = false;
				}

				return Say(echo + Prompt);
		}

		if (RejectedConfig.Contains(line))
		{
			return Say(echo + invalid + Prompt);
		}

		if (line.StartsWith("interface ", StringComparison.Ordinal))
		{
			_configSubMode = "if";
		}

		_applied.Add(line);
		return Say(echo + Prompt);
	}
}
