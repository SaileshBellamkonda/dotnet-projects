// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.TestDoubles;

/// <summary>
/// A small Fortinet FortiOS CLI simulator for <see cref="ScriptedDeviceTransport"/>: the post-login banner, the FortiOS
/// version and virtual domain status, the console output mode (<c>show full-configuration system console</c>), <c>config global</c>, nested <c>config</c>/<c>edit</c>/<c>next</c>/<c>end</c> blocks with the changing prompt,
/// <c>abort</c>, and rejected configuration lines.
/// </summary>
/// <remarks>
/// <para>
/// Transcripts follow what the Fortinet driver expects: every command is echoed with <c>\r\n</c>, output lines end
/// with <c>\r\n</c>, and the prompt follows without a trailing newline. Prompts look like <c>FGT-01 # </c> and, inside a block,
/// <c>FGT-01 (system) # </c>. With virtual domains enabled the console settings are only reachable inside
/// <c>config global</c>.
/// </para>
/// <para>
/// Like FortiOS, the lines of a block are held until the block ends: <c>end</c> applies them (<see cref="AppliedConfig"/>, and the console output mode),
/// <c>abort</c> discards them and leaves every open block, and a disconnect discards them too. <see cref="PendingConfig"/> lists what an open block holds.
/// A <c>config</c> line inside an <c>edit</c> is refused (no such sub-table) and so is <c>set output</c> outside the console block, which is what makes
/// commands typed into a block that was left open observable: they fail, and the closing <c>end</c> applies the half-entered edit.
/// </para>
/// </remarks>
/// <param name="hostname">The device host name.</param>
/// <param name="version">The FortiOS version, for example <c>v7.0.5</c> or <c>v6.4.9</c>.</param>
/// <param name="virtualDomains">Whether virtual domains are enabled.</param>
/// <param name="outputMode">The console output mode at login: <c>more</c> or <c>standard</c>.</param>
/// <param name="postLoginBanner">Whether the device asks to press <c>a</c> to accept a post-login banner.</param>
internal sealed class FortinetScript(string hostname = "FGT-01", string version = "v7.0.5", bool virtualDomains = false, string outputMode = "more", bool postLoginBanner = false)
{
	private readonly List<(bool IsConfig, string Name)> _contexts = [];

	private readonly List<string> _applied = [];

	private readonly List<string> _pending = [];

	private string? _pendingOutputMode;

	private Action? _close;

	private bool _awaitingBanner = postLoginBanner;

	/// <summary>Gets the host name.</summary>
	public string Hostname { get; } = hostname;

	/// <summary>Gets the FortiOS version.</summary>
	public string Version { get; } = version;

	/// <summary>Gets whether virtual domains are enabled.</summary>
	public bool VirtualDomains { get; } = virtualDomains;

	/// <summary>Gets the console output mode.</summary>
	public string OutputMode { get; private set; } = outputMode;

	/// <summary>Gets whether the user logged out (the channel is closed).</summary>
	public bool LoggedOut { get; private set; }

	/// <summary>Gets the configuration lines the device applied, in order (including block starts and ends): a block counts once it has ended.</summary>
	public IReadOnlyList<string> AppliedConfig => _applied;

	/// <summary>Gets the lines that the open blocks hold and that neither <c>end</c> nor <c>abort</c> has resolved yet.</summary>
	public IReadOnlyList<string> PendingConfig => _pending;

	/// <summary>Gets how many times <c>abort</c> discarded an open block.</summary>
	public int AbortCount { get; private set; }

	/// <summary>Gets whether a block is open (the prompt shows a context).</summary>
	public bool InBlock => _contexts.Count > 0;

	/// <summary>Gets the configuration commands the device rejects with a parse error.</summary>
	public HashSet<string> RejectedConfig { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the names of the sub-tables that may be opened with <c>config &lt;name&gt;</c> inside an <c>edit</c> (none by default: the tables the tests use have none).</summary>
	public HashSet<string> SubTables { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the canned output of <c>show</c> and <c>get</c> commands, keyed by the full command.</summary>
	public Dictionary<string, string[]> ShowOutputs { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the current prompt.</summary>
	public string Prompt => _contexts.Count == 0 ? $"{Hostname} # " : $"{Hostname} ({_contexts[^1].Name}) # ";

	private bool InGlobal => _contexts.Exists(static context => context.IsConfig && context.Name == "global");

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
		transport.Emit(_awaitingBanner ? "\r\n(Press 'a' to accept):" : "\r\n" + Prompt);
		return transport;
	}

	private static IReadOnlyList<ScriptChunk> Say(string text) => [new ScriptChunk(text)];

	private IReadOnlyList<ScriptChunk> Respond(string data)
	{
		if (_awaitingBanner)
		{
			if (data.StartsWith('a'))
			{
				_awaitingBanner = false;
				return Say("\r\n" + Prompt);
			}

			return [];
		}

		string line = data.TrimEnd('\r', '\n');
		string echo = line + "\r\n";
		if (line.Length == 0)
		{
			return Say("\r\n" + Prompt);
		}

		switch (line)
		{
			case "get system status | grep Virtual":
				return Say(echo + $"Virtual domain configuration: {(VirtualDomains ? "multiple" : "disable")}\r\n" + Prompt);

			case "get system status | grep Version":
				return Say(echo + $"Version: FortiGate-VM64 {Version},build0304,220222 (GA)\r\n" + Prompt);

			case "show full-configuration system console":
				return Say(echo + ConsoleAccessible($"config system console\r\n    set output {OutputMode}\r\nend\r\n"));

			case "set output standard" or "set output more" when _contexts.Count > 0 && _contexts[^1].Name == "console":
				_pendingOutputMode = line["set output ".Length..];
				_pending.Add(line);
				return Say(echo + Prompt);

			case "exit":
				// A disconnect discards whatever an open block collected.
				_pending.Clear();
				_pendingOutputMode = null;
				LoggedOut = true;
				_close?.Invoke();
				return Say(echo);

			case "end":
				if (_contexts.Count > 0)
				{
					_pending.Add(line);
				}

				PopBlock();
				FlushClosedBlocks();
				return Say(echo + Prompt);

			case "next":
				if (_contexts.Count > 0 && !_contexts[^1].IsConfig)
				{
					_pending.Add(line);
					_contexts.RemoveAt(_contexts.Count - 1);
				}

				return Say(echo + Prompt);

			case "abort":
				if (_contexts.Count == 0)
				{
					return Say(echo + "command parse error before 'abort'\r\nCommand fail. Return code -61\r\n" + Prompt);
				}

				AbortCount++;
				_contexts.Clear();
				_pending.Clear();
				_pendingOutputMode = null;
				return Say(echo + Prompt);
		}

		// With virtual domains the hardware of the ports belongs to the global scope: at the top level these commands are rejected.
		if (VirtualDomains && !InGlobal && IsGlobalOnly(line))
		{
			return Say(echo + $"command parse error before '{line.Split(' ')[1]}'\r\nCommand fail. Return code -61\r\n" + Prompt);
		}

		if (line.StartsWith("config ", StringComparison.Ordinal))
		{
			// There is no such sub-table below an edit (the tables these tests use have none), unless the test names one.
			return _contexts.Count > 0 && !_contexts[^1].IsConfig && !SubTables.Contains(line.Split(' ')[^1])
				? Say(echo + $"command parse error before '{line.Split(' ')[1]}'\r\nCommand fail. Return code -61\r\n" + Prompt)
				: StartBlock(line, echo);
		}

		if (ShowOutputs.TryGetValue(line, out string[]? output))
		{
			return Say(echo + string.Concat(output.Select(static text => text + "\r\n")) + Prompt);
		}

		// 'set output' belongs to the console block only: anywhere else it is not an attribute of the table.
		if (RejectedConfig.Contains(line) || _contexts.Count == 0 || line.StartsWith("set output ", StringComparison.Ordinal))
		{
			return Say(echo + $"command parse error before '{line.Split(' ')[0]}'\r\nCommand fail. Return code -61\r\n" + Prompt);
		}

		if (line.StartsWith("edit ", StringComparison.Ordinal))
		{
			_contexts.Add((false, line["edit ".Length..].Trim('"')));
		}

		_pending.Add(line);
		return Say(echo + Prompt);
	}

	private static bool IsGlobalOnly(string line) =>
		line.StartsWith("get system interface physical ", StringComparison.Ordinal) || line.StartsWith("diagnose hardware deviceinfo nic ", StringComparison.Ordinal);

	private string ConsoleAccessible(string text) =>
		VirtualDomains && !InGlobal
			? "Command fail. Return code -3\r\n" + Prompt
			: text + Prompt;

	private IReadOnlyList<ScriptChunk> StartBlock(string line, string echo)
	{
		string[] words = line.Split(' ');
		_contexts.Add((true, words[^1]));
		_pending.Add(line);
		return Say(echo + Prompt);
	}

	// Applies what the blocks hold once no table (a block other than the config global scope) is open any more.
	private void FlushClosedBlocks()
	{
		if (_contexts.Exists(static context => context.IsConfig && context.Name != "global"))
		{
			return;
		}

		_applied.AddRange(_pending);
		_pending.Clear();
		if (_pendingOutputMode is not null)
		{
			OutputMode = _pendingOutputMode;
			_pendingOutputMode = null;
		}
	}

	private void PopBlock()
	{
		while (_contexts.Count > 0)
		{
			(bool isConfig, string _) = _contexts[^1];
			_contexts.RemoveAt(_contexts.Count - 1);
			if (isConfig)
			{
				break;
			}
		}
	}
}
