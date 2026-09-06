// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// What a session knows about the prompt of its device: the prompt it saw last, the base prompt that every mode of the session shares, and the mode the last prompt shows.
/// </summary>
/// <remarks>
/// <para>
/// The state is driven by two operations. <see cref="Observe"/> records a prompt that a read ended at: it changes the current prompt, the prompt block and the mode, and never the base prompt.
/// <see cref="Rebase"/> derives the base prompt from a prompt text, which is the only way the base prompt changes, and it is refused (with the state left as it was) for a text that holds no prompt.
/// </para>
/// <para>
/// The current prompt that <see cref="Observe"/> records is the prompt of the last line of the text, not the whole line (see <see cref="Cut"/>): a line that shows the prompt several times, or one that holds what a
/// user typed after the prompt, never becomes part of it, which matters because a session builds the end of the reply to a command from the current prompt.
/// </para>
/// <para>
/// The rules that turn a text into a prompt come from the <see cref="PromptSpec"/> of the platform: the terminators that end a prompt, the decoration in front of the name, the length limit and the suffix rule
/// of the base prompt, the rules that map a prompt to a mode, and the pattern that recognizes a prompt of several lines. The instance keeps no other state, belongs to one session and is not thread safe.
/// </para>
/// </remarks>
internal sealed partial class PromptState
{
	// A pattern that matches nothing, for a platform that names neither terminators nor a pattern (the descriptor check refuses such a platform; this keeps the engine safe all the same).
	private const string NEVER_MATCHES = @"[^\s\S]";

	private readonly PromptSpec _spec;

	private readonly PatternCache _patterns;

	/// <summary>Initializes a new instance of the <see cref="PromptState"/> class.</summary>
	/// <param name="descriptor">The description of the platform; its <see cref="PlatformDescriptor.Prompt"/> holds the rules.</param>
	/// <param name="patterns">The pattern cache of the session, which turns the patterns of the rules into expressions.</param>
	/// <exception cref="ArgumentNullException"><paramref name="descriptor"/> or <paramref name="patterns"/> is <see langword="null"/>.</exception>
	internal PromptState(PlatformDescriptor descriptor, PatternCache patterns)
	{
		ArgumentNullException.ThrowIfNull(descriptor);
		ArgumentNullException.ThrowIfNull(patterns);

		_spec = descriptor.Prompt;
		_patterns = patterns;
	}

	/// <summary>Gets the prompt that was seen last.</summary>
	/// <value>
	/// The prompt of the last line of the last observed text: the trimmed line cut at the end of its prompt by <see cref="Cut"/> (the line itself when no terminator qualifies); the prompt up to its terminator after
	/// <see cref="Rebase"/>. Empty before the first prompt.
	/// </value>
	internal string Current { get; private set; } = string.Empty;

	/// <summary>Gets the last prompt with all of its lines.</summary>
	/// <value>The text of the last observed prompt, trimmed and not cut; the same as <see cref="Current"/> for a prompt of one line that holds nothing after its prompt. Empty before the first prompt.</value>
	internal string Block { get; private set; } = string.Empty;

	/// <summary>Gets the base prompt: the part of the prompt that stays the same in every mode.</summary>
	/// <value>The base prompt <see cref="Rebase"/> derived last; empty before that.</value>
	internal string Base { get; private set; } = string.Empty;

	/// <summary>Gets the mode that the last observed prompt shows.</summary>
	/// <value>The mode of the first rule of the platform that matches the prompt, <see cref="PlatformMode.User"/> when no rule matches, and <see cref="PlatformMode.Unknown"/> before the first prompt.</value>
	internal PlatformMode Mode { get; private set; } = PlatformMode.Unknown;

	/// <summary>Gets the pattern text that finds a prompt at the end of a text.</summary>
	/// <param name="prompt">The prompt rules of a platform.</param>
	/// <returns>The pattern of the rules when they name one; otherwise a pattern built from the terminators: a terminator, then blanks, at the very end of the text, or with nothing but log messages (<see cref="PromptSpec.LogMessagePattern"/>) after it.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="prompt"/> is <see langword="null"/>.</exception>
	internal static string PatternOf(PromptSpec prompt)
	{
		ArgumentNullException.ThrowIfNull(prompt);

		if (prompt.Pattern is { } pattern)
		{
			return pattern;
		}

		string alternatives = TerminatorAlternatives(prompt.Terminators);
		return alternatives.Length == 0 ? NEVER_MATCHES : $@"(?:{alternatives})[ \t]*{LogMessages.EndOfText(prompt.LogMessagePattern)}";
	}

	/// <summary>Cuts a prompt line off at the end of its prompt.</summary>
	/// <param name="line">The line, which may hold what the user typed after the prompt.</param>
	/// <param name="terminators">The terminators of the platform, in the order they are tried; an empty one is ignored.</param>
	/// <returns>
	/// The trimmed line up to and including the first terminator that ends the line or is followed by white space; of several terminators, the one listed first that qualifies somewhere in the line decides.
	/// The trimmed line itself when no terminator qualifies.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="line"/> or <paramref name="terminators"/> is <see langword="null"/>.</exception>
	internal static string Cut(string line, IReadOnlyList<string> terminators)
	{
		ArgumentNullException.ThrowIfNull(line);
		ArgumentNullException.ThrowIfNull(terminators);

		string trimmed = line.Trim();
		int end = EndOfPrompt(trimmed, terminators);
		return end < 0 ? trimmed : trimmed[..end];
	}

	/// <summary>Records a prompt that a read ended at.</summary>
	/// <param name="promptText">The text of the prompt: the prompt of its last line is the current prompt, and all of it is the block the mode rules look at.</param>
	/// <exception cref="ArgumentNullException"><paramref name="promptText"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The current prompt is the prompt of the last line, not the whole line: the trimmed line is cut at the end of its prompt by <see cref="Cut"/> with the terminators of the platform. A device that prints its
	/// prompt several times on one line (<c>router# router# router#</c>) therefore gives <c>router#</c>, and so does a line that holds what a user typed after the prompt (<c>router# show clock</c>). A line in which no
	/// terminator qualifies stays as the trimmed line. The block is the whole text, trimmed, and the mode is decided from the block, so neither depends on the cut.
	/// </para>
	/// <para>The base prompt is not changed.</para>
	/// </remarks>
	internal void Observe(string promptText)
	{
		ArgumentNullException.ThrowIfNull(promptText);

		string block = promptText.Trim();
		Block = block;
		Current = Cut(TerminalText.LastLine(block), _spec.Terminators);
		Mode = ModeOf(block);
	}

	private static string TerminatorAlternatives(IReadOnlyList<string> terminators)
	{
		List<string> escaped = [];
		foreach (string terminator in terminators)
		{
			if (!string.IsNullOrEmpty(terminator))
			{
				escaped.Add(Regex.Escape(terminator));
			}
		}

		return string.Join('|', escaped);
	}

	// Where the prompt of a trimmed line ends (exclusive), or -1 when no terminator ends it. The terminators are tried in the order they are listed, and each one at every place it occurs in the line.
	private static int EndOfPrompt(string line, IReadOnlyList<string> terminators)
	{
		foreach (string terminator in terminators)
		{
			if (string.IsNullOrEmpty(terminator))
			{
				continue;
			}

			int index = line.IndexOf(terminator, StringComparison.Ordinal);
			while (index >= 0)
			{
				int end = index + terminator.Length;
				if (end == line.Length || char.IsWhiteSpace(line[end]))
				{
					return end;
				}

				index = line.IndexOf(terminator, index + 1, StringComparison.Ordinal);
			}
		}

		return -1;
	}

	private PlatformMode ModeOf(string block)
	{
		foreach (ModeRule rule in _spec.Modes)
		{
			if (_patterns.Get(rule.Pattern, rule.Options).IsMatch(block))
			{
				return rule.Mode;
			}
		}

		return PlatformMode.User;
	}
}
