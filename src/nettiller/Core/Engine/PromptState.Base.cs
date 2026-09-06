// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <content>
/// The base prompt: how it is derived from a prompt, and the pattern that finds a prompt line of it in a text.
/// </content>
internal sealed partial class PromptState
{
	/// <summary>Gets the base prompt of the prompt the session knows the device to have now.</summary>
	/// <value><see cref="Base"/> when the current prompt is a prompt line of it (also in another mode), otherwise the base prompt of the current prompt: the device draws another prompt than the one <see cref="Base"/> was derived from. <see cref="Base"/> when the current prompt gives none.</value>
	internal string KnownBase => IsLineOf(Base, Current) || BaseOf(Current) is not { Length: > 0 } seen ? Base : seen;

	/// <summary>Derives the base prompt from a prompt text, and makes that prompt the current one.</summary>
	/// <param name="promptText">The text of the prompt; only its last line is used.</param>
	/// <exception cref="ArgumentNullException"><paramref name="promptText"/> is <see langword="null"/>.</exception>
	/// <exception cref="DevicePromptNotFoundException">The last line is empty, or no terminator of the platform ends a prompt in it; the message states the length of the line and never quotes it, and the state is left as it was.</exception>
	internal void Rebase(string promptText)
	{
		ArgumentNullException.ThrowIfNull(promptText);

		string line = TerminalText.LastLine(promptText).Trim();
		if (line.Length == 0)
		{
			throw new DevicePromptNotFoundException("No device prompt could be recognised in the received text.");
		}

		int end = EndOfPrompt(line, _spec.Terminators);
		if (end < 0)
		{
			throw new DevicePromptNotFoundException($"The last line ({line.Length} characters) does not end with a known prompt terminator.");
		}

		string prompt = line[..end];
		Base = BaseOf(prompt);
		Current = prompt;
	}

	/// <summary>Gets the pattern text that recognizes a prompt line of a base prompt.</summary>
	/// <param name="basePrompt">The base prompt, which is escaped.</param>
	/// <returns>A pattern for a whole line that starts with the base prompt and ends in a terminator, at the very end of the text or with nothing but log messages after it. With <see cref="RegexOptions.Multiline"/> the line can follow other lines.</returns>
	internal string BaseLinePattern(string basePrompt) => $@"^\r*{PromptAtStart(basePrompt)}[ \t]*{LogMessages.EndOfText(_spec.LogMessagePattern)}";

	/// <summary>Gets the expression for a line that begins with the whole prompt of the base prompt: the decoration of the platform, the name, the mode part and a terminator.</summary>
	/// <returns>The expression, or <see langword="null"/> while there is no base prompt. Behind the terminator a line may go on, except where the base prompt is only a terminator: then the bare prompt alone counts.</returns>
	internal Regex? PromptStart()
	{
		if (Base.Length == 0)
		{
			return null;
		}

		// A prompt that is nothing but a terminator has no name, so a line that merely starts with it is output.
		string end = _spec.Terminators.Contains(Base, StringComparer.Ordinal) ? @"[ \t\r]*\z" : string.Empty;
		return _patterns.Get($@"^\r*{PromptAtStart(Base)}{end}", RegexOptions.None);
	}

	/// <summary>Gets the pattern text of the prompt of a base prompt, up to and including its terminator.</summary>
	/// <param name="basePrompt">The base prompt, which is escaped.</param>
	/// <returns>A pattern without anchors: the decoration of the platform, when the line has it, the base prompt, and the shortest text up to a terminator. A base prompt that is only a terminator stands for itself, with nothing after it.</returns>
	/// <remarks>A <c>/</c> directly after a base prompt that is a plain name does not count: it names another context of the device (<c>firewall/context#</c>), whose prompt is not this one. A base prompt that holds a path
	/// (<c>user@host:~</c>) goes on with one in a directory below.</remarks>
	internal string PromptAtStart(string basePrompt)
	{
		string lead = _spec.BasePromptLead is { } decoration ? $"(?:{decoration})?" : string.Empty;
		string alternatives = TerminatorAlternatives(_spec.Terminators);
		if (alternatives.Length == 0)
		{
			return NEVER_MATCHES;
		}

		// A prompt that is nothing but a terminator has no name to tell its line by, so only the bare prompt counts: a line that merely starts with it is output.
		if (_spec.Terminators.Contains(basePrompt, StringComparer.Ordinal))
		{
			return lead + Regex.Escape(basePrompt);
		}

		bool plainName = basePrompt.Length > 0 && char.IsLetterOrDigit(basePrompt[^1]) && !basePrompt.Contains('/', StringComparison.Ordinal);
		string first = plainName ? @"[^/\r\n]" : @"[^\r\n]";
		return $@"{lead}{Regex.Escape(basePrompt)}(?:{first}[^\r\n]*?)??(?:{alternatives})";
	}

	/// <summary>Gets the pattern text of any terminator of the platform.</summary>
	/// <value>The escaped terminators as a group; a pattern that matches nothing for a platform that names none.</value>
	internal string AnyTerminator
	{
		get
		{
			string alternatives = TerminatorAlternatives(_spec.Terminators);
			return alternatives.Length == 0 ? NEVER_MATCHES : $"(?:{alternatives})";
		}
	}

	/// <summary>Says whether a line is the prompt line of this device, in any of its modes.</summary>
	/// <param name="line">One line, without its line feed.</param>
	/// <returns><see langword="true"/> for a prompt line of <see cref="Base"/> or of <see cref="KnownBase"/>.</returns>
	internal bool IsPromptLine(string line) => IsLineOf(Base, line) || IsLineOf(KnownBase, line);

	private bool IsLineOf(string basePrompt, string line) =>
		basePrompt.Length > 0 && _patterns.Get(BaseLinePattern(basePrompt), RegexOptions.None).IsMatch(line.TrimEnd('\r'));

	// The rules run in this order: the terminator, the decoration in front (so that the length limit counts the name), the length limit, and the suffix, which the platform writes for a name that is already shortened.
	private string BaseOf(string prompt)
	{
		string name = prompt;
		foreach (string terminator in _spec.Terminators)
		{
			if (terminator.Length > 0 && prompt.EndsWith(terminator, StringComparison.Ordinal))
			{
				name = prompt[..^terminator.Length];
				break;
			}
		}

		// A prompt that is only a terminator: it is all there is to recognize the device by.
		if (name.Length == 0)
		{
			return prompt;
		}

		if (_spec.BasePromptLead is { } lead)
		{
			Match decoration = _patterns.Get(lead, RegexOptions.None).Match(name);

			// Decoration that is all of the name stays, or no line could be recognized.
			if (decoration.Success && decoration.Index == 0 && decoration.Length < name.Length)
			{
				name = name[decoration.Length..];
			}
		}

		if (_spec.BasePromptMaxLength is { } length && name.Length > length)
		{
			name = name[..length];
		}

		if (_spec.BasePromptStrip is { } strip)
		{
			Match suffix = _patterns.Get($@"(?:{strip})\z", _spec.BasePromptStripOptions).Match(name);
			if (suffix.Success)
			{
				name = name[..suffix.Index];
			}
		}

		return name;
	}
}
