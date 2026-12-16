// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Core.Engine;

internal sealed partial class SessionContext
{
	/// <summary>Removes the secrets of the session from a text that goes into an exception, and redacts it when the session redacts its output.</summary>
	/// <param name="text">The text.</param>
	/// <returns>The text with every secret masked.</returns>
	internal override string Scrub(string? text) => Emit(_secrets.Scrub(text));

	/// <inheritdoc/>
	internal override string ScrubReply(string? output) => EmitReply(_secrets.Scrub(output));

	/// <inheritdoc/>
	internal override string ScrubMatched(string matched, string output, int position)
	{
		ArgumentNullException.ThrowIfNull(matched);
		ArgumentNullException.ThrowIfNull(output);

		if (OutputRedaction is null)
		{
			return _secrets.Scrub(matched);
		}

		// The text that matched can be part of a line, which no rule may recognize on its own, so the whole lines that hold it are given instead, redacted with the lines around them. The position says which occurrence matched.
		if (matched.Length == 0 || position < 0 || position >= output.Length)
		{
			return ConfigRedactor.MASK;
		}

		int first = output.AsSpan(0, position).Count('\n');
		int last = first + matched.AsSpan().TrimEnd('\n').Count('\n');
		string[] lines = EmitReply(_secrets.Scrub(output)).Split('\n');
		return first < lines.Length ? string.Join('\n', lines[first..Math.Min(last + 1, lines.Length)]).TrimEnd('\r', '\n') : ConfigRedactor.MASK;
	}

	/// <summary>Gets device text, or a text made from it, as the session hands it to its caller.</summary>
	/// <param name="text">The text as the device printed it.</param>
	/// <returns><paramref name="text"/> itself when the session does not redact its output, otherwise the redacted text. A redaction that fails masks every line of the text: this never throws, because it runs where the device may already have been changed.</returns>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A redaction that fails (a rule of a plugin that throws, a text that never settles) must neither hand out the text nor replace the outcome of the operation, which may already have changed the device: the text is masked instead.")]
	internal string Emit(string text)
	{
		if (OutputRedaction is not { } redaction)
		{
			return text;
		}

		try
		{
			return MaskRewritten(text, redaction.RedactOutput(MaskEchoes(text)));
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			return MaskEveryLine(text);
		}
	}

	/// <summary>Gets the text of a reply of the device as the session hands it to its caller.</summary>
	/// <param name="text">The reply, or the part of it that the caller is given.</param>
	/// <returns>As <see cref="Emit"/>; every line masked while the reply before was not given whole (<see cref="ReplyOpen"/>), because its rest can be anywhere in this text, away from what a rule needs to recognize it.</returns>
	internal string EmitReply(string text) => ReplyOpen ? MaskEveryLine(text) : Emit(text);

	/// <summary>Gets the text of a reply that was read to the prompt as the session hands it to its caller, and notes that the device owes nothing more.</summary>
	/// <param name="text">The reply; empty when nothing was read, which changes nothing.</param>
	/// <returns>As <see cref="EmitReply"/>.</returns>
	internal string TakeReply(string text)
	{
		string given = EmitReply(text);
		if (text.Length > 0)
		{
			ReplyOpen = false;
		}

		return given;
	}

	/// <summary>Gets whether the device may still owe the rest of a reply that the caller was not given whole.</summary>
	/// <value>Set by a read that did not end at the prompt, a failed operation and a raw write; never set by a session that does not redact its output.</value>
	internal bool ReplyOpen { get; private set; }

	/// <summary>Notes that the device may still owe the rest of a reply. Does nothing when the session does not redact its output.</summary>
	internal void LeaveReplyOpen() => ReplyOpen |= OutputRedaction is not null;

	/// <summary>Notes that a reply was read to the prompt.</summary>
	internal void CloseReply() => ReplyOpen = false;

	/// <summary>Determines whether a text that was read ends at the prompt of the device.</summary>
	/// <param name="text">The text, as read.</param>
	/// <returns><see langword="true"/> when its last line, which has not ended, is a prompt of the device of this session; <see langword="false"/> when it is not, or the prompt is not known.</returns>
	internal bool EndsAtPrompt(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		string basePrompt = Prompt.Base;
		return basePrompt.Length > 0 && Patterns.Get(Prompt.BaseLinePattern(basePrompt), RegexOptions.None).IsMatch(text[(text.LastIndexOf('\n') + 1)..]);
	}

	/// <summary>Gets the number of sent lines that the session remembers to mask their echo.</summary>
	/// <value>Zero for a session that does not redact its output, and after <see cref="ForgetSentLines"/>.</value>
	internal int RememberedLineCount => _sentLines.Count;

	/// <summary>Remembers, of the lines that are about to be sent for the caller, those that the redaction masks, so that their echo is masked too. Does nothing when the session does not redact its output.</summary>
	/// <param name="lines">The lines, in the order they are sent: a rule that follows the blocks of a configuration sees them as one text.</param>
	/// <exception cref="DeviceUnsupportedException">The lines would make the session remember more than it can; nothing of them is remembered, and the caller sends none of them.</exception>
	/// <remarks>The device echoes a line behind its prompt, where a rule that starts at the start of a line cannot see it. A line is remembered for as long as the session lives, because a later reply can repeat it.</remarks>
	internal void NoteSentLines(IEnumerable<string> lines)
	{
		if (OutputRedaction is not { } redaction)
		{
			return;
		}

		string[] sent = [.. lines];
		string[] redacted = RedactSentLines(redaction, sent);
		Dictionary<string, string> added = new(StringComparer.Ordinal);
		int characters = 0;
		for (int index = 0; index < sent.Length && index < redacted.Length; index++)
		{
			string line = sent[index].Trim();
			string masked = redacted[index].Trim();
			if (line.Length > 0 && !string.Equals(line, masked, StringComparison.Ordinal) && !_sentLines.ContainsKey(line) && added.TryAdd(line, masked))
			{
				characters += line.Length;
			}
		}

		if (_sentLines.Count + added.Count > MAX_REMEMBERED_LINES || _rememberedCharacters + characters > MAX_REMEMBERED_CHARACTERS)
		{
			throw new DeviceUnsupportedException(TOO_MANY_SECRET_LINES_MESSAGE);
		}

		foreach ((string line, string masked) in added)
		{
			_sentLines[line] = masked;
		}

		_rememberedCharacters += characters;
	}

	/// <summary>Forgets the sent lines, which hold secrets, when the session closes.</summary>
	internal void ForgetSentLines()
	{
		_sentLines.Clear();
		_rememberedCharacters = 0;
	}

	// A redaction that fails counts every line as one that holds a secret.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A redaction that fails must not stop the lines from being treated as secrets.")]
	private static string[] RedactSentLines(ConfigRedaction redaction, string[] sent)
	{
		try
		{
			return redaction.RedactOutput(string.Join('\n', sent)).Split('\n');
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			return [.. sent.Select(static _ => ConfigRedactor.MASK)];
		}
	}

	// Every line that holds anything becomes the mask; the line ends stay, so that the lines can still be counted.
	private static string MaskEveryLine(string text) =>
		string.Join('\n', text.Split('\n').Select(static line => string.IsNullOrWhiteSpace(line) ? line : MaskedLine(line)));

	private static string MaskedLine(string line) => line.EndsWith('\r') ? ConfigRedactor.MASK + "\r" : ConfigRedactor.MASK;

	// A line of what the device wrote that a terminal would not show the way its text reads is masked wherever a part of it is handed out: a carriage return that ends no line can split a value from the keyword a rule needs, and a sequence that is taken out
	// can hide that the device showed another text. Every part of such a line is masked, and no rule is asked: the raw line, a terminal and the engine can each read it differently.
	private string MaskRewritten(string text, string redacted)
	{
		if (Engine.RawLines is not { Any: true } rawLines)
		{
			return redacted;
		}

		if (rawLines.Overflowed)
		{
			return MaskEveryLine(redacted);
		}

		IReadOnlyList<string> hidden = rawLines.HiddenKeys(_secrets.Scrub);
		string[] given = text.Split('\n');
		string[] lines = redacted.Split('\n');
		for (int index = 0; index < lines.Length && index < given.Length; index++)
		{
			if (RawLineTracker.Shows(hidden, given[index]))
			{
				lines[index] = MaskedLine(lines[index]);
			}
		}

		return string.Join('\n', lines);
	}

	// A line of a reply that ends in a remembered line is the echo of it, behind whatever prompt the device drew. The longest line is tried first, because it can hold a secret more than a shorter one that it ends in.
	// A line that ends in one only once its control characters are taken out is masked whole.
	private string MaskEchoes(string text)
	{
		if (_sentLines.Count == 0)
		{
			return text;
		}

		Regex? message = LogMessageAtStart;
		string[] lines = text.Split('\n');
		for (int index = 0; index < lines.Length; index++)
		{
			string content = lines[index].TrimEnd(' ', '\t', '\r');
			bool found = false;
			foreach ((string sent, string masked) in _sentLines)
			{
				// A log message of the device can follow the echo on its line.
				int at = content.LastIndexOf(sent, StringComparison.Ordinal);
				if (at >= 0 && (at + sent.Length == content.Length || message?.IsMatch(content.AsSpan(at + sent.Length)) is true))
				{
					lines[index] = string.Concat(content.AsSpan(0, at), masked, lines[index].AsSpan(at + sent.Length));
					found = true;
					break;
				}
			}

			if (!found && TerminalForms.HoldsControls(content) && ShowsSentLine(content))
			{
				lines[index] = MaskedLine(lines[index]);
			}
		}

		return string.Join('\n', lines);
	}

	private bool ShowsSentLine(string content)
	{
		string[] shown = [TerminalForms.Stripped(content).TrimEnd(), TerminalForms.Erased(content).TrimEnd(), TerminalForms.Overstruck(content).TrimEnd()];
		return _sentLines.Keys.Any(sent => shown.Any(form => form.EndsWith(sent, StringComparison.Ordinal)));
	}

	/// <summary>Gets the tail of a text that fits in an exception, with the secrets masked.</summary>
	/// <param name="text">The text.</param>
	/// <returns>At most <c>8192</c> of the last characters, scrubbed. A session that redacts its output redacts the whole text before it cuts it, and masks a last line that had not ended.</returns>
	/// <remarks>
	/// The text is scrubbed before it is cut, so a secret that the cut would split is masked whole and its end is not left behind. Only the end of the text is scrubbed (the whole of it can be many megabytes):
	/// the part that is looked at starts as far in front of the cut as the longest secret is long, which holds every secret that reaches the part that is kept. A secret that began in front of that part shows
	/// only its end at the front of the scrubbed text, where nothing can recognise it, so as many characters as that end can be long are dropped from the front.
	/// </remarks>
	internal string Tail(string text)
	{
		if (OutputRedaction is not null)
		{
			// Redacted before it is cut, so a cut never leaves the end of a secret behind; a last line that had not ended can hold a part of a secret that no rule recognizes yet.
			string redacted = EmitReply(_secrets.Scrub(text));
			int unended = redacted.LastIndexOf('\n') + 1;
			if (unended < redacted.Length)
			{
				redacted = string.Concat(redacted.AsSpan(0, unended), ConfigRedactor.MASK);
			}

			return redacted.Length > MAX_PARTIAL_OUTPUT_CHARS ? redacted[^MAX_PARTIAL_OUTPUT_CHARS..] : redacted;
		}

		if (text.Length <= MAX_PARTIAL_OUTPUT_CHARS)
		{
			return Scrub(text);
		}

		int reach = _secrets.LongestLength;
		int start = Math.Max(0, text.Length - MAX_PARTIAL_OUTPUT_CHARS - reach);
		string scrubbed = Scrub(text[start..]);
		if (start > 0 && reach > 1)
		{
			scrubbed = scrubbed[Math.Min(scrubbed.Length, reach - 1)..];
		}

		return scrubbed.Length > MAX_PARTIAL_OUTPUT_CHARS ? scrubbed[^MAX_PARTIAL_OUTPUT_CHARS..] : scrubbed;
	}

	// A log message of the platform at the start of a text, or null for a platform that names none.
	private Regex? LogMessageAtStart => Descriptor.Prompt.LogMessagePattern is { } message ? Patterns.Get($@"\A[ \t]*(?:{message})", RegexOptions.None) : null;

	/// <summary>Gets the echo of a line without the log messages the device printed into it.</summary>
	/// <param name="echo">The echo as it was read.</param>
	/// <param name="line">The line that was written, without white space around it.</param>
	/// <returns><paramref name="line"/> when the echo holds a message, otherwise <paramref name="echo"/>.</returns>
	internal string EchoWithoutLogMessages(string echo, string line) =>
		Descriptor.Prompt.LogMessagePattern is { } message && Patterns.Get(message, RegexOptions.None).IsMatch(echo) ? line : echo;
}
