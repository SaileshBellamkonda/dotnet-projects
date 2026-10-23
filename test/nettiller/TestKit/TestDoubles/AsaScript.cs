// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.TestDoubles;

/// <summary>
/// A small Cisco ASA CLI simulator for <see cref="ScriptedDeviceTransport"/>: user, privileged, and configuration modes,
/// the enable and <c>login</c> exchanges, paging and width commands (rejected at the unprivileged prompt), multiple security contexts
/// (<c>changeto</c>), saving, and canned <c>show</c> output.
/// </summary>
/// <remarks>
/// The script plays the documented ASA dialogue: every command is echoed with <c>\r\n</c>, output lines end with
/// <c>\r\n</c>, and the prompt follows without a trailing newline. In a security context the prompt is
/// <c>host/context#</c>; the mode (user, privileged, configuration) survives a context change, so a context switched
/// from configuration mode prints <c>host/context(config)#</c>.
/// </remarks>
/// <param name="hostname">The device host name.</param>
/// <param name="enableSecret">The enable password.</param>
/// <param name="loginUser">The user name accepted by <c>login</c>.</param>
/// <param name="loginPassword">The password accepted by <c>login</c>.</param>
/// <param name="startPrivileged">Whether the login lands in privileged mode.</param>
internal sealed class AsaScript(string hostname = "ciscoasa", string? enableSecret = "s3cret", string loginUser = "admin", string loginPassword = "l0gin", bool startPrivileged = false)
{
	private readonly string? _enableSecret = enableSecret;

	private readonly string _loginUser = loginUser;

	private readonly string _loginPassword = loginPassword;

	private readonly List<string> _applied = [];

	private Action? _close;

	private LoginStep _login;

	private string _enteredUser = string.Empty;

	private bool _awaitingPassword;

	private string? _configSubMode;

	private enum LoginStep
	{
		None,
		User,
		Password,
	}

	/// <summary>Gets the host name.</summary>
	public string Hostname { get; } = hostname;

	/// <summary>Gets the current security context, or <see langword="null"/> in the system or single-context mode.</summary>
	public string? Context { get; private set; }

	/// <summary>Gets whether the session is in privileged mode.</summary>
	public bool Privileged { get; private set; } = startPrivileged;

	/// <summary>Gets whether the session is in configuration mode.</summary>
	public bool InConfig { get; private set; }

	/// <summary>Gets whether the user logged out (the channel is closed).</summary>
	public bool LoggedOut { get; private set; }

	/// <summary>Gets how many times the configuration was saved.</summary>
	public int SaveCount { get; private set; }

	/// <summary>Gets or sets whether <c>terminal width</c> is rejected, like ASA releases where the command is unavailable.</summary>
	public bool RejectTerminalWidth { get; set; }

	/// <summary>Gets or sets whether <c>configure terminal</c> is refused, like a context without configuration rights.</summary>
	public bool RefuseConfigMode { get; set; }

	/// <summary>Gets or sets whether <c>login</c> never accepts the credentials.</summary>
	public bool RejectLogin { get; set; }

	/// <summary>Gets the canned output of <c>show</c> commands, keyed by the full command.</summary>
	public Dictionary<string, string[]> ShowOutputs { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the configuration commands the device accepted, in order.</summary>
	public IReadOnlyList<string> AppliedConfig => _applied;

	/// <summary>Gets the configuration commands the device rejects with an invalid-input error.</summary>
	public HashSet<string> RejectedConfig { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the current prompt.</summary>
	public string Prompt
	{
		get
		{
			string name = Context is null ? Hostname : $"{Hostname}/{Context}";
			if (InConfig)
			{
				return _configSubMode is null ? $"{name}(config)#" : $"{name}(config-{_configSubMode})#";
			}

			return Privileged ? $"{name}#" : $"{name}>";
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
		transport.Emit("\r\nType help or '?' for a list of available commands.\r\n" + Prompt);
		return transport;
	}

	private static IReadOnlyList<ScriptChunk> Say(string text) => [new ScriptChunk(text)];

	private IReadOnlyList<ScriptChunk> Respond(string data)
	{
		string line = data.TrimEnd('\r', '\n');
		string echo = line + "\r\n";
		const string INVALID = "ERROR: % Invalid input detected at '^' marker.\r\n";

		if (_awaitingPassword)
		{
			_awaitingPassword = false;
			if (string.Equals(line, _enableSecret, StringComparison.Ordinal))
			{
				Privileged = true;
				return Say("\r\n" + Prompt);
			}

			return Say("\r\nAccess denied\r\n" + Prompt);
		}

		if (_login != LoginStep.None)
		{
			return RespondToLogin(line);
		}

		if (line.Length == 0)
		{
			return Say("\r\n" + Prompt);
		}

		if (line.StartsWith("changeto ", StringComparison.Ordinal))
		{
			return ChangeContext(line, echo, INVALID);
		}

		if (InConfig)
		{
			return RespondInConfig(line, echo, INVALID);
		}

		switch (line)
		{
			case "terminal pager 0":
				return Say(echo + (Privileged ? string.Empty : INVALID) + Prompt);

			case "terminal width 511":
				return Say(echo + (!Privileged || RejectTerminalWidth ? INVALID : string.Empty) + Prompt);

			case "enable":
				if (!Privileged)
				{
					_awaitingPassword = true;
					return Say(echo + "Password: ");
				}

				return Say(echo + Prompt);

			case "login":
				_login = LoginStep.User;
				return Say(echo + "Username: ");

			case "disable":
				Privileged = false;
				return Say(echo + Prompt);

			case "configure terminal":
				if (!Privileged || RefuseConfigMode)
				{
					return Say(echo + INVALID + Prompt);
				}

				InConfig = true;
				_configSubMode = null;
				return Say(echo + Prompt);

			case "write mem":
				if (!Privileged)
				{
					return Say(echo + INVALID + Prompt);
				}

				SaveCount++;
				return Say(echo + "Building configuration...\r\nCryptochecksum: 7a4d9b1c 8c1e2f3d 5b6a7c8d 9e0f1a2b \r\n\r\n4526 bytes copied in 0.190 secs\r\n[OK]\r\n" + Prompt);

			case "exit":
			case "logout":
				LoggedOut = true;
				_close?.Invoke();
				return Say(echo + "\r\nLogoff\r\n");

			default:
				if (ShowOutputs.TryGetValue(line, out string[]? output))
				{
					return Say(echo + string.Concat(output.Select(static text => text + "\r\n")) + Prompt);
				}

				return Say(echo + INVALID + Prompt);
		}
	}

	private IReadOnlyList<ScriptChunk> RespondToLogin(string line)
	{
		if (_login == LoginStep.User)
		{
			_enteredUser = line;
			_login = LoginStep.Password;
			return Say(line + "\r\nPassword: ");
		}

		_login = LoginStep.None;
		if (!RejectLogin && string.Equals(_enteredUser, _loginUser, StringComparison.Ordinal) && string.Equals(line, _loginPassword, StringComparison.Ordinal))
		{
			Privileged = true;
			return Say("\r\n" + Prompt);
		}

		// Authentication failed: the device asks for the user name again.
		_login = LoginStep.User;
		return Say("\r\nAuthentication failed.\r\nUsername: ");
	}

	private IReadOnlyList<ScriptChunk> ChangeContext(string line, string echo, string invalid)
	{
		if (!Privileged)
		{
			return Say(echo + invalid + Prompt);
		}

		if (string.Equals(line, "changeto system", StringComparison.Ordinal))
		{
			Context = null;
			return Say(echo + Prompt);
		}

		const string PREFIX = "changeto context ";
		if (line.StartsWith(PREFIX, StringComparison.Ordinal))
		{
			Context = line[PREFIX.Length..];
			return Say(echo + Prompt);
		}

		return Say(echo + invalid + Prompt);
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

			case "terminal width 511":
				return Say(echo + (RejectTerminalWidth ? invalid : string.Empty) + Prompt);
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
