// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// The one rule for the text of an Enter sequence: what a setting may hold, and how the names <c>CR</c>, <c>LF</c> and <c>CRLF</c> stand for the characters.
/// </summary>
/// <remarks>
/// <para>
/// An Enter sequence is one or two characters, each a carriage return (<c>\r</c>) or a line feed (<c>\n</c>). A setting that is bound from configuration is a string, and only a JSON file can hold a control character, so those settings also
/// accept the names <c>CR</c>, <c>LF</c> and <c>CRLF</c>, compared ignoring case and ignoring white space around them. A setting that is made in code, such as the sequence of a <see cref="TerminalSpec"/> or of a connection,
/// takes the characters only (<see cref="RequireCharacters"/>). The texts of the refusals are fixed and never repeat the value.
/// </para>
/// </remarks>
public static class EnterSequenceText
{
	/// <summary>The most characters an Enter sequence holds.</summary>
	internal const int MAX_LENGTH = 2;

	/// <summary>The refusal of an empty or missing sequence.</summary>
	internal const string EMPTY_MESSAGE = "The Enter sequence must not be empty.";

	/// <summary>The refusal of a text that is neither the characters nor one of the names.</summary>
	internal const string INVALID_MESSAGE = "The Enter sequence must be CR, LF, CRLF, or one or two carriage return or line feed characters.";

	/// <summary>The refusal of a sequence that is not made of the characters.</summary>
	internal const string CHARACTERS_MESSAGE = "The Enter sequence must hold one or two carriage return or line feed characters.";

	/// <summary>Reads the text of a setting: the characters themselves, or one of the names <c>CR</c>, <c>LF</c> and <c>CRLF</c>.</summary>
	/// <param name="text">The text of the setting.</param>
	/// <param name="sequence">The characters of the sequence when the text is valid; otherwise <see langword="null"/>.</param>
	/// <param name="problem">The fixed refusal when the text is not valid; otherwise <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when the text is valid.</returns>
	public static bool TryParse([NotNullWhen(true)] string? text, [NotNullWhen(true)] out string? sequence, [NotNullWhen(false)] out string? problem)
	{
		if (string.IsNullOrEmpty(text))
		{
			sequence = null;
			problem = EMPTY_MESSAGE;
			return false;
		}

		if (IsCharacters(text))
		{
			sequence = text;
			problem = null;
			return true;
		}

		string? named = text.Trim().ToUpperInvariant() switch
		{
			"CR" => "\r",
			"LF" => "\n",
			"CRLF" => "\r\n",
			_ => null,
		};
		sequence = named;
		problem = named is null ? INVALID_MESSAGE : null;
		return named is not null;
	}

	/// <summary>Reads the text of a setting like <see cref="TryParse"/>, and throws when it is not valid.</summary>
	/// <param name="text">The text of the setting.</param>
	/// <param name="parameterName">The name of the parameter or property that carries the text, for the exception.</param>
	/// <returns>The characters of the sequence.</returns>
	/// <exception cref="ArgumentException"><paramref name="text"/> is not valid; the message is fixed and holds no part of the text.</exception>
	public static string Parse(string? text, string parameterName) =>
		TryParse(text, out string? sequence, out string? problem) ? sequence : throw new ArgumentException(problem, parameterName);

	/// <summary>Tells whether a text is a valid sequence of characters, with no name accepted.</summary>
	/// <param name="text">The text.</param>
	/// <returns><see langword="true"/> when the text has one or two characters and each is a carriage return or a line feed.</returns>
	public static bool IsCharacters([NotNullWhen(true)] string? text) =>
		text is { Length: >= 1 and <= MAX_LENGTH } && text.All(static character => character is '\r' or '\n');

	/// <summary>Checks a sequence that is made in code, which holds the characters and no name.</summary>
	/// <param name="text">The sequence.</param>
	/// <param name="parameterName">The name of the parameter or property that carries the sequence, for the exception.</param>
	/// <returns><paramref name="text"/>, unchanged.</returns>
	/// <exception cref="ArgumentException"><paramref name="text"/> is empty, is longer than two characters, or holds another character; the message is fixed and holds no part of the text.</exception>
	public static string RequireCharacters(string? text, string parameterName) =>
		IsCharacters(text) ? text : throw new ArgumentException(CHARACTERS_MESSAGE, parameterName);
}
