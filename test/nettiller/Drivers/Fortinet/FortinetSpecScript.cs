// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.TestDoubles;

namespace GoldBull.NetTiller.Drivers.Fortinet;

/// <summary>
/// A small scripted FortiOS device written from the behaviour the driver has to show: the two probes, the console block, the scopes, the post-login banner, and the lines the device stops at with a question.
/// </summary>
internal sealed class FortinetSpecScript
{
	internal const string PROMPT = "FGT-01 # ";

	internal const string PASSWORD_QUESTION = "Please enter current administrator password: ";

	internal const string SHOW_CONSOLE = "show full-configuration system console";

	private const string INTERRUPT = "\u0003";

	private readonly List<string> _blocks = [];

	private bool _bannerPending;

	private string? _setOutput;

	public FortinetSpecScript(ManualTimeProvider time)
	{
		Time = time;
		Transport = new ScriptedDeviceTransport(time, PROMPT) { Responder = Respond };
	}

	public ManualTimeProvider Time { get; }

	public ScriptedDeviceTransport Transport { get; }

	/// <summary>The rows of the reply to the release probe.</summary>
	public string ReleaseRows { get; set; } = "Version: FortiGate-VM64 v7.4.1,build2463\r\nTimezone DB Version: 1.003\r\n";

	/// <summary>The rows of the reply to the virtual domain probe.</summary>
	public string VirtualDomainRows { get; set; } = "Virtual domain configuration: disable\r\n";

	/// <summary>The console output mode of the device.</summary>
	public string OutputMode { get; set; } = "more";

	/// <summary>The reply to the console read; <see langword="null"/> for the usual one.</summary>
	public string? ConsoleReply { get; set; }

	/// <summary>Lines the device answers with the given text instead of acting on them.</summary>
	public Dictionary<string, string> Replies { get; } = new(StringComparer.Ordinal);

	/// <summary>Lines the device never answers.</summary>
	public HashSet<string> Silent { get; } = new(StringComparer.Ordinal);

	/// <summary>A line in front of whose reply the device draws a prompt, well before the reply itself.</summary>
	public string? LatePromptBefore { get; set; }

	/// <summary>Whether the interrupt sequence brings the prompt back.</summary>
	public bool AnswersInterrupt { get; set; } = true;

	/// <summary>The lines written, without their line ends.</summary>
	public IReadOnlyList<string> Lines => [.. Transport.Writes.Select(static write => write.TrimEnd('\r', '\n')).Where(static line => line.Length > 0)];

	public void ShowBanner(string text, string sameChunk = "")
	{
		_bannerPending = true;
		Transport.Emit(text + sameChunk);
	}

	public Task<DeviceSession> OpenAsync(bool normalizeLineEndings = true, TimeSpan? sessionCloseTimeout = null, ILogger? logger = null, bool? verifyEcho = null) =>
		DeviceSession.CreateAsync(
			Transport,
			TestSessions.Options("fortinet", Time, normalizeLineEndings: normalizeLineEndings, sessionCloseTimeout: sessionCloseTimeout, logger: logger, verifyCommandEchoOverride: verifyEcho),
			TestSessions.Token);

	private string Prompt => _blocks.Count == 0 ? PROMPT : $"FGT-01 ({_blocks[^1]}) # ";

	private IReadOnlyList<ScriptChunk> Respond(string data)
	{
		if (data == "a\r" && _bannerPending)
		{
			_bannerPending = false;
			return [new ScriptChunk("\r\n" + Prompt)];
		}

		if (data == INTERRUPT)
		{
			return AnswersInterrupt ? [new ScriptChunk("\r\n" + Prompt)] : [];
		}

		string line = data.TrimEnd('\r', '\n');
		if (_bannerPending || Silent.Contains(line))
		{
			return [];
		}

		if (line.Length == 0)
		{
			return [new ScriptChunk("\r\n" + Prompt)];
		}

		if (Replies.TryGetValue(line, out string? reply))
		{
			// A reply that ends in a question has no prompt behind it.
			return [new ScriptChunk(line + "\r\n" + reply + (IsQuestion(reply) ? string.Empty : "\r\n" + Prompt))];
		}

		string answer = line + "\r\n" + Act(line) + Prompt;
		return line == LatePromptBefore
			? [new ScriptChunk("\r\n" + Prompt), new ScriptChunk(answer, TimeSpan.FromSeconds(1))]
			: [new ScriptChunk(answer)];
	}

	private static bool IsQuestion(string reply) =>
		reply.EndsWith(PASSWORD_QUESTION, StringComparison.Ordinal) || reply.TrimEnd().EndsWith("(y/n)", StringComparison.Ordinal);

	private string Act(string line)
	{
		switch (line)
		{
			case "get system status | grep Virtual":
				return VirtualDomainRows;
			case "get system status | grep Version":
				return ReleaseRows;
			case SHOW_CONSOLE:
				return ConsoleReply ?? $"config system console\r\n    set output {OutputMode}\r\nend\r\n";
			case "config global":
				_blocks.Add("global");
				return string.Empty;
			case "config system console":
				_blocks.Add("console");
				return string.Empty;
			case "abort":
				_blocks.Clear();
				return string.Empty;
			case "end" when _blocks.Count > 0:
				if (_blocks[^1] == "console" && _setOutput is not null)
				{
					OutputMode = _setOutput;
				}

				_blocks.RemoveAt(_blocks.Count - 1);
				return string.Empty;
			default:
				if (line.StartsWith("set output ", StringComparison.Ordinal))
				{
					_setOutput = line["set output ".Length..];
				}
				else if (line.StartsWith("config ", StringComparison.Ordinal))
				{
					_blocks.Add(line["config ".Length..].Replace(' ', '.'));
				}

				return string.Empty;
		}
	}
}
