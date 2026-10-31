// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.TestDoubles;

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// A scripted ASA for the preparation and the <c>login</c> exchange: it echoes each line, keeps its mode, and lets a test replace the reply to any line.
/// </summary>
internal sealed class CiscoAsaExchangeDevice
{
	internal const string USER_PROMPT = "ciscoasa> ";

	internal const string PRIVILEGED_PROMPT = "ciscoasa# ";

	private const string CONFIG_PROMPT = "ciscoasa(config)# ";

	private bool _privileged;

	private bool _config;

	// What the next line answers: nothing (a command), or a question of the firewall.
	private Question _asked;

	internal CiscoAsaExchangeDevice()
	{
		Transport = new ScriptedDeviceTransport(Time) { Responder = Respond };
		_ = Transport.Emit("Type help or '?' for a list of available commands.\r\n" + USER_PROMPT);
	}

	private enum Question
	{
		None,
		EnableSecret,
		UserName,
		Password,
	}

	internal ManualTimeProvider Time { get; } = new();

	internal ScriptedDeviceTransport Transport { get; }

	/// <summary>Gets the replies a test puts in place of those of the firewall, by the line that was written, without its line end.</summary>
	internal Dictionary<string, IReadOnlyList<ScriptChunk>> Replies { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the lines after whose reply the firewall draws its prompt a second time, and how long after the reply; the empty line is every Enter on its own.</summary>
	internal Dictionary<string, TimeSpan> DrawnAgain { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the lines that were written, without their line ends, the empty ones left out.</summary>
	internal IReadOnlyList<string> Lines => [.. Transport.Writes.Select(static write => write.TrimEnd('\r', '\n')).Where(static line => line.Length > 0)];

	private string Prompt => _config ? CONFIG_PROMPT : _privileged ? PRIVILEGED_PROMPT : USER_PROMPT;

	private IReadOnlyList<ScriptChunk> Respond(string write)
	{
		string line = write.TrimEnd('\r', '\n');
		if (Replies.TryGetValue(line, out IReadOnlyList<ScriptChunk>? replaced))
		{
			// The replaced reply ends the question that was open; a password that is replaced still grants the privileged mode.
			_asked = Question.None;
			_privileged |= line == TestSessions.PASSWORD;
			return replaced;
		}

		switch (_asked)
		{
			case Question.EnableSecret:
				_asked = Question.None;
				_privileged = true;
				return Drawn(line, "\r\n" + Prompt);

			case Question.UserName:
				_asked = Question.Password;
				return [new ScriptChunk(line + "\r\nPassword: ")];

			case Question.Password:
				_asked = Question.None;
				_privileged = true;
				return [new ScriptChunk("\r\n" + Prompt)];

			default:
				return Drawn(line, line.Length == 0 ? "\r\n" + Prompt : line + "\r\n" + Run(line));
		}
	}

	private IReadOnlyList<ScriptChunk> Drawn(string line, string reply) =>
		DrawnAgain.TryGetValue(line, out TimeSpan later) ? [new ScriptChunk(reply), new ScriptChunk("\r\n" + Prompt, later)] : [new ScriptChunk(reply)];

	private string Run(string command)
	{
		switch (command)
		{
			case "terminal pager 0" or "terminal width 511" when !_privileged:
				return "ERROR: % Invalid input detected at '^' marker.\r\n" + Prompt;

			case "enable":
				_asked = Question.EnableSecret;
				return "Password: ";

			case "login":
				_asked = Question.UserName;
				return "Username: ";

			case "configure terminal":
				_config = true;
				return Prompt;

			case "end":
				_config = false;
				return Prompt;

			default:
				return Prompt;
		}
	}
}
