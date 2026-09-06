// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Text;

namespace GoldBull.NetTiller.Core.Detection;

/// <content>
/// One detection run: the reads and writes on the session, the attribution of what is read to the command that produced it, and the scores.
/// </content>
public sealed partial class SignatureDeviceTypeDetector
{
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
	private sealed class Run(ProbeChannel channel, Rule[] greetings, DeviceTypeDetectionOptions options, TimeProvider time)
	{
		// An unfinished line is kept for the next read, so that a greeting split between two reads is still seen. A greeting line is far shorter, and the value stays below the least reply length of the options.
		private const int MAX_CARRY_LENGTH = 512;

		// The longest wait for the login text: long enough for a CLI that starts after a pause, and paid once by a device that prints nothing.
		private static readonly TimeSpan _loginWait = TimeSpan.FromSeconds(5);

		// The silence that ends a reply with neither a match nor a prompt: well above the pause of about 1.2 s that a CLI can make inside one reply, and well below the probe timeout.
		private static readonly TimeSpan _followUpWait = TimeSpan.FromSeconds(3);

		private static readonly DeviceTypeDetectionOptions _defaults = new();

		// The wordings with which command line interfaces reject a command.
		private static readonly SearchValues<string> _rejections = SearchValues.Create(
			[
				"Invalid input",
				"Invalid command",
				"Unrecognized command",
				"Unknown command",
				"Unknown action",
				"Ambiguous command",
				"command not found",
				"bad command name",
				"syntax error",
				"Incorrect usage",
				"Parsing error",
				"% Error",
			],
			StringComparison.OrdinalIgnoreCase);

		// The last character of the prompts of shells and network command line interfaces.
		private static readonly SearchValues<char> _promptEnds = SearchValues.Create("#>$%]");

		private readonly long _started = time.GetTimestamp();

		private readonly TimeSpan _probeTimeout = options.ProbeTimeout is { } timeout && timeout > TimeSpan.Zero ? timeout : _defaults.ProbeTimeout!.Value;

		private readonly TimeSpan _quiet = options.QuietPeriod ?? _defaults.QuietPeriod!.Value;

		private readonly Dictionary<string, int> _scores = new(StringComparer.Ordinal);

		// The signatures whose pattern ran out of match time: each costs that time once.
		private readonly HashSet<Rule> _spent = [];

		private readonly List<string> _sent = [];

		private string _carry = string.Empty;

		// Whether the device has echoed a line, and whether the login and every reply so far ended at a prompt and were read in full: together they say whether a reply without an echo can be attributed.
		private bool _echoes;

		private bool _idle;

		/// <summary>Gets whether another line may be written: no platform has reached the early-stop accuracy and time is left.</summary>
		internal bool CanSend => !Reached && Left > TimeSpan.Zero;

		private bool Reached => _scores.Values.Any(score => score >= options.EarlyStopAccuracy);

		private TimeSpan Left => options.TotalTimeout - time.GetElapsedTime(_started);

		/// <summary>Reads what the device printed at login, until it is quiet at a prompt or the wait is over.</summary>
		/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
		/// <returns>A task that completes when the login text was judged.</returns>
		internal async ValueTask ListenAsync(CancellationToken cancellationToken)
		{
			TimeSpan wait = Shorter(_loginWait, _probeTimeout);
			long listening = time.GetTimestamp();
			StringBuilder login = new();
			bool held = false;
			while (!Reached)
			{
				TimeSpan left = Shorter(wait - time.GetElapsedTime(listening), Left);
				if (left <= TimeSpan.Zero)
				{
					break;
				}

				ProbeReply reply = await channel.ReadAsync(_quiet, left, options.MaxProbeOutputLength - login.Length, cancellationToken).ConfigureAwait(false);
				held = StaysBuffered(reply);
				string text = login.Append(reply.Text).ToString();
				_ = Judge(text, greetings);
				if (reply.Truncated || text.Length >= options.MaxProbeOutputLength || EndsAtPrompt(text))
				{
					break;
				}
			}

			string heardAtLogin = login.ToString();
			_idle = !held && EndsAtPrompt(heardAtLogin);
			_carry = UnfinishedLine(heardAtLogin);
		}

		/// <summary>Writes one line and reads its reply until it is complete or a limit is reached, scoring the signatures that the reply matches.</summary>
		/// <param name="command">The line to write.</param>
		/// <param name="rules">The signatures judged against the reply; none for a line of the session setup.</param>
		/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
		/// <returns>A task that completes when the reply was judged.</returns>
		internal async ValueTask AskAsync(string command, Rule[] rules, CancellationToken cancellationToken)
		{
			_sent.Add(command);
			await channel.WriteLineAsync(command, cancellationToken).ConfigureAwait(false);

			long asked = time.GetTimestamp();
			StringBuilder received = new();
			string text = string.Empty;
			string? answer = null;
			bool echoed = false;
			bool heard = false;
			bool held = false;
			while (true)
			{
				TimeSpan left = Shorter(_probeTimeout - time.GetElapsedTime(asked), Left);
				if (left <= TimeSpan.Zero)
				{
					break;
				}

				// A silent device gets the whole probe timeout; one that printed something is followed only while it goes on printing.
				ProbeReply reply = await channel.ReadAsync(_quiet, heard ? Shorter(_followUpWait, left) : left, options.MaxProbeOutputLength - received.Length, cancellationToken).ConfigureAwait(false);
				Overhear(reply.Text);
				held = StaysBuffered(reply);

				text = received.Append(reply.Text).ToString();
				answer = AnswerTo(command, text, out echoed);
				_echoes |= echoed;
				bool full = reply.Truncated || text.Length >= options.MaxProbeOutputLength;
				if (answer is not null)
				{
					// Without an echo neither a match nor a prompt ends the read: what arrived first may be a repaint or a notice that precedes the echo.
					if (full || (echoed && (Matches(answer, rules) || EndsAtPrompt(text))))
					{
						break;
					}
				}
				else if (full)
				{
					// Left over from an earlier reply: dropped, so that it does not use up the length of this one.
					_ = received.Clear().Append(UnfinishedLine(text));
				}

				if (heard && reply.Text.Length == 0)
				{
					break;
				}

				heard |= reply.Text.Length > 0;
			}

			// A reply without an echo is judged only now that the read is over and no echo followed.
			if (!echoed)
			{
				_ = Matches(answer, rules);
			}

			_idle &= !held && EndsAtPrompt(text);
		}

		/// <summary>Gets the result of the run so far.</summary>
		/// <returns>The candidates, the highest accuracy first and equal accuracies by device type.</returns>
		internal DeviceTypeDetectionResult Result()
		{
			DeviceTypeMatch[] candidates =
			[
				.. _scores
					.OrderByDescending(static score => score.Value)
					.ThenBy(static score => score.Key, StringComparer.Ordinal)
					.Select(static score => new DeviceTypeMatch(score.Key, score.Value)),
			];

			return candidates is [DeviceTypeMatch best, ..] ? new(candidates, best.DeviceType, best.Accuracy) : new(candidates, null, 0);
		}

		private static TimeSpan Shorter(TimeSpan first, TimeSpan second) => first < second ? first : second;

		// A read that ran out of time leaves its text in the buffer of the session, where the next read finds it again.
		private static bool StaysBuffered(ProbeReply reply) => reply.TimedOut && reply.Text.Length > 0;

		private static string UnfinishedLine(string text)
		{
			string line = text[(text.LastIndexOf('\n') + 1)..];
			return line.Length <= MAX_CARRY_LENGTH ? line : string.Empty;
		}

		private static bool EndsAtPrompt(ReadOnlySpan<char> text)
		{
			ReadOnlySpan<char> visible = text.TrimEnd(" \t");
			return !visible.IsEmpty && _promptEnds.Contains(visible[^1]);
		}

		// An echo is a line that ends with the command, with nothing or a prompt before it: an error text that quotes the command is none.
		private static bool IsEcho(ReadOnlySpan<char> line, string command)
		{
			ReadOnlySpan<char> visible = line.TrimEnd();
			if (!visible.EndsWith(command, StringComparison.Ordinal))
			{
				return false;
			}

			ReadOnlySpan<char> before = visible[..^command.Length].TrimEnd();
			return before.IsEmpty || _promptEnds.Contains(before[^1]);
		}

		// The reply to a command is what follows the last echo of it, up to the echo of another line that was written: what comes before belongs to an earlier line. A device that has never echoed, and owes no
		// earlier reply, is taken at its word. Otherwise the text cannot be attributed, and the result is null.
		private string? AnswerTo(string command, string text, out bool echoed)
		{
			StringBuilder answer = new();
			echoed = false;
			bool own = false;
			bool others = false;
			for (int start = 0, end; start < text.Length; start = end)
			{
				int feed = text.IndexOf('\n', start);
				end = feed < 0 ? text.Length : feed + 1;
				ReadOnlySpan<char> line = text.AsSpan(start, end - start);
				if (IsEcho(line, command))
				{
					echoed = own = true;
					_ = answer.Clear();
				}
				else if (IsEchoOfAnother(line, command))
				{
					own = false;
					others = true;
				}
				else if (own)
				{
					_ = answer.Append(line);
				}
			}

			if (echoed)
			{
				return answer.ToString();
			}

			return !_echoes && _idle && !others ? text : null;
		}

		private bool IsEchoOfAnother(ReadOnlySpan<char> line, string command)
		{
			foreach (string other in _sent)
			{
				if (!string.Equals(other, command, StringComparison.Ordinal) && IsEcho(line, other))
				{
					return true;
				}
			}

			return false;
		}

		// A greeting that arrives late, inside a later reply, counts like one read at login.
		private void Overhear(string text)
		{
			string heard = _carry + text;
			_ = Judge(heard, greetings);
			_carry = UnfinishedLine(heard);
		}

		private bool Matches(string? answer, Rule[] rules) => answer is not null && !answer.AsSpan().ContainsAny(_rejections) && Judge(answer, rules);

		private bool Judge(string text, Rule[] rules)
		{
			bool matched = false;
			foreach (Rule rule in rules)
			{
				if (_spent.Contains(rule))
				{
					continue;
				}

				try
				{
					if (channel.Pattern(rule.Pattern, rule.Options).IsMatch(text))
					{
						_scores[rule.Platform] = Math.Max(_scores.GetValueOrDefault(rule.Platform), rule.Priority);
						matched = true;
					}
				}
				catch (RegexMatchTimeoutException)
				{
					_ = _spent.Add(rule);
				}
			}

			return matched;
		}
	}
}
