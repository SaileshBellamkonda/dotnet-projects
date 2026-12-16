// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Vyos;

public sealed partial class VyosCapturedSessionTests
{
	/// <summary>A device that answers with the captured replies of a real VyOS, keeping a candidate and the configuration mode.</summary>
	private sealed class CapturedVyos
	{
		private readonly List<string> _candidate = [];

		private readonly List<string> _commits = [];

		/// <summary>Gets whether the session is in configuration mode.</summary>
		public bool InConfig { get; private set; }

		/// <summary>Gets the lines staged and not yet committed.</summary>
		public IReadOnlyList<string> Candidate => _candidate;

		/// <summary>Gets the commit commands that succeeded.</summary>
		public IReadOnlyList<string> Commits => _commits;

		/// <summary>Gets or sets whether the device repaints its prompt and the typed line after the echo of <c>set terminal length 0</c> (150 ms later, no prompt behind it yet) and answers a bare Enter 250 ms late.</summary>
		public bool LateRepaint { get; set; }

		/// <summary>Gets or sets how long after the stale configuration prompt the rest of the captured refusal to exit arrives; zero delivers the capture as one chunk.</summary>
		public TimeSpan RefusalGap { get; set; }

		/// <summary>Gets or sets the reply to <c>save</c>; the default is the silent one a real VyOS 2026.03 gives.</summary>
		public string SaveReply { get; set; } = VyosTranscripts.SAVE;

		/// <summary>Gets how many saves succeeded (the reply was not the captured failure).</summary>
		public int SaveCount { get; private set; }

		/// <summary>Gets whether a commit is not saved yet; any <c>save</c>, a failed one included, clears it (as the real device does), which is what the <c>exit</c> warning reports.</summary>
		public bool Unsaved { get; private set; }

		private string Prompt => InConfig ? VyosTranscripts.CONFIG_PROMPT : VyosTranscripts.OPERATIONAL_PROMPT;

		/// <summary>Creates a transport positioned at the banner and the first prompt.</summary>
		/// <param name="time">The fake clock.</param>
		/// <param name="banner">The login output up to and including the first prompt.</param>
		/// <returns>The transport.</returns>
		public ScriptedDeviceTransport Attach(ManualTimeProvider time, string banner = VyosTranscripts.INITIAL)
		{
			ScriptedDeviceTransport transport = new(time, VyosTranscripts.OPERATIONAL_PROMPT)
			{
				Responder = Respond,
			};
			transport.Emit(banner);
			return transport;
		}

		private static IReadOnlyList<ScriptChunk> Say(string text) => [new ScriptChunk(text)];

		private IReadOnlyList<ScriptChunk> Respond(string data)
		{
			string line = data.TrimEnd('\r', '\n');
			string echo = line + "\r\n";

			switch (line)
			{
				case "":
					return LateRepaint ? [new ScriptChunk("\r\n" + Prompt, TimeSpan.FromMilliseconds(250))] : Say("\r\n" + Prompt);

				case "set terminal width 512":
					return Say(VyosTranscripts.SET_TERMINAL_WIDTH);

				case "set terminal length 0":
					return LateRepaint
						? [new ScriptChunk("set terminal length 0\r\n"), new ScriptChunk(VyosTranscripts.BASE_PROMPT + ":~$ set terminal length 0", TimeSpan.FromMilliseconds(150))]
						: Say(VyosTranscripts.SET_TERMINAL_LENGTH);

				case "show version":
					return Say(VyosTranscripts.SHOW_VERSION);

				case "show configuration":
					return Say(echo + string.Concat(VyosTranscripts.ShowConfigurationLines.Select(static text => text + "\r\n")) + Prompt);

				case "configure":
					InConfig = true;
					return Say(VyosTranscripts.CONFIGURE);

				case "set bogus path":
					return Say(VyosTranscripts.SET_BOGUS_PATH);

				case "set system snmp community SECRETCOMM authorization ro":
					return Say(VyosTranscripts.SET_SNMP_UNDER_SYSTEM);

				case "commit":
					return Commit(echo, line);

				case COMMIT_WITH_COMMENT:
					return Commit(VyosTranscripts.COMMIT_WITH_WARNING, line);

				case "save":
					Unsaved = false;
					if (!string.Equals(SaveReply, VyosTranscripts.SAVE_FAILED, StringComparison.Ordinal))
					{
						SaveCount++;
					}

					return Say(SaveReply);

				case "exit":
					return Exit(echo);

				case "exit discard":
					_candidate.Clear();
					InConfig = false;
					return Say(VyosTranscripts.EXIT_DISCARD);
			}

			if (InConfig && line.StartsWith("set ", StringComparison.Ordinal))
			{
				_candidate.Add(line);
				return Say(echo + Prompt);
			}

			return Say(echo + Prompt);
		}

		private IReadOnlyList<ScriptChunk> Commit(string reply, string line)
		{
			// VyOS validates the whole candidate; the eth9 line is the one that does not exist.
			bool fails = _candidate.Any(static candidate => candidate.Contains("eth9", StringComparison.Ordinal));
			if (!fails)
			{
				_commits.Add(line);
				_candidate.Clear();
				Unsaved = true;
			}

			string body = fails ? VyosTranscripts.COMMIT_FAILED : reply;

			// The prompt of a commit arrives more than 2.5 s after the text (a later chunk).
			return [new ScriptChunk(body), new ScriptChunk(VyosTranscripts.CONFIG_PROMPT, TimeSpan.FromSeconds(3))];
		}

		private IReadOnlyList<ScriptChunk> Exit(string echo)
		{
			if (!InConfig)
			{
				return Say(echo);
			}

			if (_candidate.Count > 0)
			{
				if (RefusalGap <= TimeSpan.Zero)
				{
					return Say(VyosTranscripts.EXIT_REFUSED);
				}

				// The capture is the stale prompt of the previous command followed by the refusal; here they arrive RefusalGap apart.
				string stale = "exit\r\n" + VyosTranscripts.CONFIG_PROMPT;
				return [new ScriptChunk(stale), new ScriptChunk(VyosTranscripts.EXIT_REFUSED[stale.Length..], RefusalGap)];
			}

			InConfig = false;
			return Say(Unsaved ? VyosTranscripts.EXIT_AFTER_COMMIT : echo + "exit\r\n" + VyosTranscripts.OPERATIONAL_PROMPT);
		}
	}
}
