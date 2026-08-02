// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.Logic.Internal;

namespace GoldBull.Json.Logic;

/// <summary>
/// Provides the text transforms behind the JSON Logic text rules (<c>excludeLines</c>, <c>includeLines</c>, <c>extract</c>,
/// <c>extractAll</c> and <c>replace</c>) so that other callers, such as pre-computed derived fields, behave exactly like the rules.
/// </summary>
/// <remarks>
/// <para>
/// JSON Logic has no operator that splits, rewrites or captures text, and the regex match rule (<c>~=</c>) only answers true or false.
/// These transforms close that gap for comparing free text such as a ticket description. Every method treats a <see langword="null"/>
/// or empty text as the empty string, rejects a text longer than <see cref="MAX_TEXT_LENGTH"/>, and reports a bad argument as a
/// <see cref="JsonLogicException"/>.
/// </para>
/// <para>
/// Lines are split on <c>\r\n</c>, <c>\n</c> or <c>\r</c> and rejoined with <c>\n</c>. Regular expressions run on the linear-time engine
/// (<see cref="RegexOptions.NonBacktracking"/>), so a pattern cannot cause catastrophic backtracking, but lookarounds, backreferences and
/// atomic groups are not supported. The default regex option is <see cref="RegexOptions.IgnoreCase"/>, as for the <c>~=</c> rule.
/// </para>
/// <para>
/// The regular expressions the transforms build are cached, because a rule that runs for every ticket would otherwise build the
/// same expression again each time. The cache belongs to <see cref="JsonLogicEngine.Default"/> and is shared by every caller of
/// these static methods and by the rules that engine parses. It is bounded (256 expressions, emptied when full), thread-safe and
/// keyed by the pattern and the options, so patterns supplied by a caller cannot make it grow without limit.
/// </para>
/// <para>
/// The three description scenarios, written as JSON Logic rules over a <c>description</c> field:
/// </para>
/// <list type="bullet">
///   <item>Exclude lines: <c>{"excludeLines":[{"var":"description"},"startsWith","Sent from"]}</c> drops every line that starts with <c>Sent from</c>.</item>
///   <item>Include lines: <c>{"includeLines":[{"var":"description"},"contains","error code"]}</c> keeps only the lines that contain <c>error code</c>.</item>
///   <item>Extract data: <c>{"extract":[{"var":"description"},"Error code:\\s*(\\w+)"]}</c> returns the code that follows <c>Error code:</c>, or <see langword="null"/>.</item>
/// </list>
/// <para>
/// <c>extract</c> returns <see langword="null"/> when nothing matches, and in JSON Logic <c>null == null</c> is true, so a rule that compares
/// two extracted values should guard them, for example <c>{"and":[{"!!":[X]},{"==":[X,Y]}]}</c>.
/// </para>
/// </remarks>
public static class JsonLogicTextTransforms
{
	/// <summary>The longest text, in characters, that a transform accepts.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Constants in this repository are UPPER_SNAKE_CASE; the name is part of the published API of the text transforms.")]
	public const int MAX_TEXT_LENGTH = 1_000_000;

	/// <summary>
	/// Removes the lines of a text that match a value.
	/// </summary>
	/// <param name="text">The text, or <see langword="null"/> for the empty text.</param>
	/// <param name="mode">How a line is compared with <paramref name="value"/>.</param>
	/// <param name="value">The text to look for, or in <see cref="TextLineMatchMode.Regex"/> mode the regular expression. It must not be empty.</param>
	/// <param name="options">
	/// In a literal mode, <c>Ordinal</c> or <c>OrdinalIgnoreCase</c> (the default). In <see cref="TextLineMatchMode.Regex"/> mode, a comma-separated list of
	/// <see cref="RegexOptions"/> names (the default is <c>IgnoreCase</c>).
	/// </param>
	/// <returns>The lines that do not match, joined with <c>\n</c>.</returns>
	/// <exception cref="JsonLogicException">An argument is not valid, the text is too long, or the regular expression is not supported.</exception>
	/// <remarks>
	/// <para>
	/// A literal mode compares the trimmed line, so an indented signature line still starts with its text. A regular expression sees the
	/// raw line.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// string body = JsonLogicTextTransforms.ExcludeLines(description, TextLineMatchMode.StartsWith, "Sent from");
	/// </code>
	/// </example>
	public static string ExcludeLines(string? text, TextLineMatchMode mode, string value, string? options = null)
		=> TextTransforms.FilterLines(text, mode, value, options, keepMatches: false, cache: JsonLogicEngine.Default.Regexes);

	/// <summary>
	/// Keeps only the lines of a text that match a value.
	/// </summary>
	/// <param name="text">The text, or <see langword="null"/> for the empty text.</param>
	/// <param name="mode">How a line is compared with <paramref name="value"/>.</param>
	/// <param name="value">The text to look for, or in <see cref="TextLineMatchMode.Regex"/> mode the regular expression. It must not be empty.</param>
	/// <param name="options">
	/// In a literal mode, <c>Ordinal</c> or <c>OrdinalIgnoreCase</c> (the default). In <see cref="TextLineMatchMode.Regex"/> mode, a comma-separated list of
	/// <see cref="RegexOptions"/> names (the default is <c>IgnoreCase</c>).
	/// </param>
	/// <returns>The lines that match, joined with <c>\n</c>.</returns>
	/// <exception cref="JsonLogicException">An argument is not valid, the text is too long, or the regular expression is not supported.</exception>
	/// <example>
	/// <code>
	/// string errors = JsonLogicTextTransforms.IncludeLines(description, TextLineMatchMode.Contains, "error code");
	/// </code>
	/// </example>
	public static string IncludeLines(string? text, TextLineMatchMode mode, string value, string? options = null)
		=> TextTransforms.FilterLines(text, mode, value, options, keepMatches: true, cache: JsonLogicEngine.Default.Regexes);

	/// <summary>
	/// Extracts one capture group of the first match of a regular expression.
	/// </summary>
	/// <param name="text">The text, or <see langword="null"/> for the empty text.</param>
	/// <param name="pattern">The regular expression. It must not be empty.</param>
	/// <param name="group">The group number; by default group 1 when the pattern has capture groups, otherwise group 0 (the whole match).</param>
	/// <param name="options">A comma-separated list of <see cref="RegexOptions"/> names; the default is <c>IgnoreCase</c>.</param>
	/// <returns>The captured text, or <see langword="null"/> when nothing matches or the group did not take part in the match.</returns>
	/// <exception cref="JsonLogicException">An argument is not valid, the text is too long, or the regular expression is not supported.</exception>
	/// <example>
	/// <code>
	/// string? code = JsonLogicTextTransforms.Extract(description, @"Error code:\s*(\w+)");
	/// </code>
	/// </example>
	public static string? Extract(string? text, string pattern, int? group = null, string? options = null)
		=> TextTransforms.Extract(text, pattern, group, options, cache: JsonLogicEngine.Default.Regexes);

	/// <summary>
	/// Extracts one capture group of every match of a regular expression.
	/// </summary>
	/// <param name="text">The text, or <see langword="null"/> for the empty text.</param>
	/// <param name="pattern">The regular expression. It must not be empty.</param>
	/// <param name="group">The group number; by default group 1 when the pattern has capture groups, otherwise group 0 (the whole match).</param>
	/// <param name="options">A comma-separated list of <see cref="RegexOptions"/> names; the default is <c>IgnoreCase</c>.</param>
	/// <returns>The captured text of each match, in order, skipping a match whose group did not take part. Empty when nothing matches.</returns>
	/// <exception cref="JsonLogicException">An argument is not valid, the text is too long, or the regular expression is not supported.</exception>
	/// <example>
	/// <code>
	/// IReadOnlyList&lt;string&gt; hosts = JsonLogicTextTransforms.ExtractAll(description, @"host=(\S+)");
	/// </code>
	/// </example>
	public static IReadOnlyList<string> ExtractAll(string? text, string pattern, int? group = null, string? options = null)
		=> TextTransforms.ExtractAll(text, pattern, group, options, cache: JsonLogicEngine.Default.Regexes);

	/// <summary>
	/// Replaces every match of a regular expression.
	/// </summary>
	/// <param name="text">The text, or <see langword="null"/> for the empty text.</param>
	/// <param name="pattern">The regular expression. It must not be empty.</param>
	/// <param name="replacement">The replacement, which may refer to groups (<c>$1</c>). It may be empty but not <see langword="null"/>.</param>
	/// <param name="options">A comma-separated list of <see cref="RegexOptions"/> names; the default is <c>IgnoreCase</c>.</param>
	/// <returns>The text with every match replaced.</returns>
	/// <exception cref="JsonLogicException">An argument is not valid, the text is too long, or the regular expression is not supported.</exception>
	/// <example>
	/// <code>
	/// string masked = JsonLogicTextTransforms.Replace(description, @"\d{4,}", "#");
	/// </code>
	/// </example>
	public static string Replace(string? text, string pattern, string replacement, string? options = null)
		=> TextTransforms.Replace(text, pattern, replacement, options, cache: JsonLogicEngine.Default.Regexes);

	/// <summary>
	/// Normalizes a text so that two texts that differ only in spacing or case compare equal.
	/// </summary>
	/// <param name="text">The text, or <see langword="null"/> for the empty text.</param>
	/// <param name="trim">Whether to remove leading and trailing white space.</param>
	/// <param name="collapseWhitespace">Whether to replace every run of white space, line breaks included, with one space.</param>
	/// <param name="ignoreCase">Whether to lower-case the text with the invariant culture.</param>
	/// <returns>The normalized text.</returns>
	/// <exception cref="JsonLogicException">The text is too long.</exception>
	public static string Normalize(string? text, bool trim = true, bool collapseWhitespace = true, bool ignoreCase = true)
		=> TextTransforms.Normalize(text, trim, collapseWhitespace, ignoreCase);

	/// <summary>
	/// Checks the arguments of a line filter without running it.
	/// </summary>
	/// <param name="mode">How a line is compared with <paramref name="value"/>.</param>
	/// <param name="value">The text to look for, or in <see cref="TextLineMatchMode.Regex"/> mode the regular expression.</param>
	/// <param name="options">The options, as for <see cref="ExcludeLines(string?, TextLineMatchMode, string, string?)"/>.</param>
	/// <returns>A message that describes the first problem, or <see langword="null"/> when the arguments are valid.</returns>
	/// <remarks>
	/// <para>
	/// Unlike the filter itself, which falls back to the default for unrecognised regular-expression options, this check reports them so
	/// that a typing mistake is found when the input is validated.
	/// </para>
	/// </remarks>
	public static string? CheckLineFilter(TextLineMatchMode mode, string? value, string? options)
		=> TextTransforms.CheckLineFilter(mode, value, options);

	/// <summary>
	/// Checks that a regular expression and its options can be used by the text transforms.
	/// </summary>
	/// <param name="pattern">The regular expression.</param>
	/// <param name="options">A comma-separated list of <see cref="RegexOptions"/> names, or <see langword="null"/> for the default.</param>
	/// <returns>A message that describes the first problem, or <see langword="null"/> when the expression is valid.</returns>
	/// <remarks>
	/// <para>
	/// The expression is built to see whether it can be (nothing is cached), so this reports a syntax error and the constructs the linear-time engine does not support.
	/// Unrecognised option names are reported, although the transforms themselves would fall back to the default.
	/// </para>
	/// </remarks>
	public static string? CheckRegex(string? pattern, string? options)
		=> TextTransforms.CheckRegex(pattern, options);
}
