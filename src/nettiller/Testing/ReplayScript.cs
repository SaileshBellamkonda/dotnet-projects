// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// A recording prepared for replay in one mode: checked, with its recorded writes turned into the text that a session has to write, and its reads turned into the readings that the writes release.
/// </summary>
/// <remarks>
/// A script is made once from a recording and shared by nothing that changes: <see cref="CreateMatcher"/> makes the matcher that holds the state of one connection. The recorded writes are masked with the masker of the connection before they are compared, in every mode, so a
/// recording made with the secrets masked and one that holds a secret in the clear are the same recording. The recorded lines of fuzzy mode are templates made from the masked text, in which the mask is matched as the text it is.
/// </remarks>
internal sealed class ReplayScript
{
	/// <summary>The message of the refusal of a recording that is not a command-line session.</summary>
	internal const string NOT_CLI_MESSAGE = "The recording is not a command-line session, so the replay protocol cannot replay it.";

	/// <summary>The message of the refusal of a recording that ended at its size limit.</summary>
	internal const string TRUNCATED_MESSAGE = "The recording ended at its size limit, so the end of the session is missing and it cannot be replayed.";

	/// <summary>The message of the refusal of a recording without entries.</summary>
	internal const string EMPTY_MESSAGE = "The recording holds no entry, so there is nothing to replay.";

	/// <summary>The message of the refusal of a recording that holds a text that was cut.</summary>
	internal const string CUT_MESSAGE = "The recording holds a text that was cut when it was written, so it cannot be replayed.";

	/// <summary>The message of the refusal of a recording that holds entries after its close.</summary>
	internal const string AFTER_CLOSE_MESSAGE = "The recording holds entries after the close of its session, so it cannot be replayed.";

	/// <summary>The message of the refusal of a recording that holds an entry whose time is negative or beyond the first 24 hours of the session.</summary>
	internal const string OFFSET_MESSAGE = "The recording holds an entry whose time is outside the first 24 hours of the session, so it cannot be replayed.";

	/// <summary>The message of the refusal of a recorded line that is not a regular expression, in fuzzy mode.</summary>
	internal const string BAD_TEMPLATE_MESSAGE = "A recorded line is not a valid regular expression, so the recording cannot be replayed in fuzzy mode.";

	private static readonly TimeSpan _matchTimeout = TimeSpan.FromSeconds(1);

	// The latest time that an entry may have: far beyond the fuse of six hours, and so far below the largest time that the clock plus a recorded distance cannot overflow it.
	private static readonly TimeSpan _maxOffset = TimeSpan.FromHours(24);

	private readonly ReplayMode _mode;

	private readonly string _expected;

	private readonly IReadOnlyList<ReplayMark> _marks;

	private readonly IReadOnlyList<FuzzyLine> _lines;

	private ReplayScript(ReplayMode mode, IReadOnlyList<ReplayEvent> leading, string expected, IReadOnlyList<ReplayMark> marks, IReadOnlyList<FuzzyLine> lines)
	{
		_mode = mode;
		Leading = leading;
		_expected = expected;
		_marks = marks;
		_lines = lines;
	}

	/// <summary>Gets the reads that stand before the first write: the device speaking first.</summary>
	/// <value>The reads, in the recorded order, each with its recorded offset as the delay from the creation of the transport.</value>
	internal IReadOnlyList<ReplayEvent> Leading { get; }

	/// <summary>Checks a recording and prepares it for replay.</summary>
	/// <param name="recording">The recording.</param>
	/// <param name="mode">The mode; it is a member of <see cref="ReplayMode"/>.</param>
	/// <param name="masker">The masker that the recorded writes are masked with.</param>
	/// <returns>The script.</returns>
	/// <exception cref="InvalidDataException">The recording cannot be replayed; the message is fixed and quotes nothing of the recording.</exception>
	internal static ReplayScript Compile(SessionRecording recording, ReplayMode mode, SecretMasker masker)
	{
		Check(recording);

		bool fuzzy = mode == ReplayMode.Fuzzy;
		StreamText expected = new(tolerant: mode != ReplayMode.Strict);
		List<ReplayEvent> leading = [];
		List<ReplayMark> marks = [];
		TimeSpan writeOffset = TimeSpan.Zero;

		foreach (TranscriptEntry entry in recording.Entries)
		{
			if (string.IsNullOrEmpty(entry.Text))
			{
				continue;
			}

			if (entry.Direction == TranscriptDirection.Write)
			{
				expected.Append(masker.Mask(entry.Text));
				marks.Add(new ReplayMark(expected.Length, []));
				writeOffset = entry.Offset;
			}
			else if (entry.Direction == TranscriptDirection.Read)
			{
				ReplayEvent read = new(marks.Count == 0 ? entry.Offset : entry.Offset - writeOffset, entry.Text);
				(marks.Count == 0 ? leading : marks[^1].Events).Add(read);
			}
		}

		string text = string.Concat(expected.Settled, expected.Tail);
		return new ReplayScript(mode, leading, text, marks, fuzzy ? Lines(text, marks) : []);
	}

	/// <summary>Makes the matcher for one connection.</summary>
	/// <param name="masker">The masker that the text of a diff is masked with.</param>
	/// <returns>A matcher that holds nothing yet.</returns>
	internal IReplayMatcher CreateMatcher(SecretMasker masker) =>
		_mode == ReplayMode.Fuzzy ? new LineReplayMatcher(_lines, masker) : new StreamReplayMatcher(_mode, _expected, _marks, masker);

	private static void Check(SessionRecording recording)
	{
		if (recording.Session.Kind != TranscriptKind.Cli)
		{
			throw new InvalidDataException(NOT_CLI_MESSAGE);
		}

		if (recording.IsTruncated)
		{
			throw new InvalidDataException(TRUNCATED_MESSAGE);
		}

		if (recording.Entries.Count == 0)
		{
			throw new InvalidDataException(EMPTY_MESSAGE);
		}

		bool closed = false;
		foreach (TranscriptEntry entry in recording.Entries)
		{
			if (closed)
			{
				throw new InvalidDataException(AFTER_CLOSE_MESSAGE);
			}

			if (entry.Direction is TranscriptDirection.Read or TranscriptDirection.Write && entry.OriginalLength is not null)
			{
				throw new InvalidDataException(CUT_MESSAGE);
			}

			if (entry.Offset < TimeSpan.Zero || entry.Offset > _maxOffset)
			{
				throw new InvalidDataException(OFFSET_MESSAGE);
			}

			closed = entry.Direction == TranscriptDirection.Close;
		}
	}

	// Cuts the compared text of the recorded writes into lines, one template each, and gives each line the reads of the recorded writes that end in it: a write that does not end its line is complete when its line is.
	private static List<FuzzyLine> Lines(string text, IReadOnlyList<ReplayMark> marks)
	{
		List<FuzzyLine> lines = [];
		List<int> ends = [];
		int start = 0;
		while (start < text.Length)
		{
			int lineFeed = text.IndexOf('\n', start);
			lines.Add(new FuzzyLine(Template(text[start..(lineFeed < 0 ? text.Length : lineFeed)])));
			start = lineFeed < 0 ? text.Length : lineFeed + 1;
			ends.Add(start);
		}

		int line = 0;
		foreach (ReplayMark mark in marks)
		{
			while (line < ends.Count && ends[line] < mark.End)
			{
				line++;
			}

			if (line < lines.Count)
			{
				lines[line].Events.AddRange(mark.Events);
			}
		}

		return lines;
	}

	// The mask in the text is the text that stands where a secret stood (eight asterisks, which as a pattern are quantifiers that follow each other and are refused), so it is matched as the text it is. The template is checked on its own first, so that a line that closes the group of the anchored expression and opens another cannot pass for valid.
	private static Regex Template(string line)
	{
		string pattern = line.Replace(SecretMasker.MASK, Regex.Escape(SecretMasker.MASK), StringComparison.Ordinal);
		try
		{
			_ = new Regex(pattern, RegexOptions.CultureInvariant, _matchTimeout);
			return new Regex(@"\A(?:" + pattern + @")\z", RegexOptions.CultureInvariant, _matchTimeout);
		}
		catch (ArgumentException)
		{
			throw new InvalidDataException(BAD_TEMPLATE_MESSAGE);
		}
	}
}
