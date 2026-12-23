// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic.Internal;

/// <summary>
/// Provides the regular-expression plumbing shared by the regex match operator and the text operators: option parsing, linear-time
/// expressions and the mapping of engine failures to <see cref="JsonLogicException"/>.
/// </summary>
/// <remarks>
/// <para>
/// The regex match operator (<c>~=</c>) and the text operators share <see cref="ResolveOptions(string?)"/> so that the two cannot
/// drift: an absent, blank or unrecognised option string means <see cref="RegexOptions.IgnoreCase"/>.
/// </para>
/// <para>
/// The text operators build their expressions with <see cref="RegexOptions.NonBacktracking"/>, whose matching time is linear in the
/// input, and with <see cref="MATCH_TIMEOUT"/> as a second line of defence. Constructs that engine cannot evaluate (lookarounds,
/// backreferences, atomic groups, conditionals, balancing groups, <see cref="RegexOptions.RightToLeft"/> and
/// <see cref="RegexOptions.ECMAScript"/>) are reported as a <see cref="JsonLogicException"/> with a clear message.
/// </para>
/// </remarks>
internal static class LogicRegex
{
	/// <summary>The longest time a single regular-expression match may take before it is abandoned.</summary>
	internal static readonly TimeSpan MATCH_TIMEOUT = TimeSpan.FromSeconds(1);

	/// <summary>The options used when none are given or when parsing them fails.</summary>
	private const RegexOptions DEFAULT_OPTIONS = RegexOptions.IgnoreCase;

	/// <summary>
	/// Tries to parse a comma-separated list of <see cref="RegexOptions"/> flag names.
	/// </summary>
	/// <param name="value">The option names, or <see langword="null"/> or white space for the default.</param>
	/// <param name="options">The parsed options, or <see cref="RegexOptions.IgnoreCase"/> for a blank value.</param>
	/// <returns><see langword="true"/> when the value is blank or a valid flag string; otherwise <see langword="false"/>.</returns>
	internal static bool TryParseOptions(string? value, out RegexOptions options)
	{
		if (string.IsNullOrWhiteSpace(value))
		{
			options = DEFAULT_OPTIONS;
			return true;
		}

		return Enum.TryParse(value, ignoreCase: true, out options);
	}

	/// <summary>
	/// Resolves <see cref="RegexOptions"/> from a string, falling back to <see cref="RegexOptions.IgnoreCase"/>.
	/// </summary>
	/// <param name="value">A comma-separated list of option names, or <see langword="null"/> or white space.</param>
	/// <returns>The parsed options when <paramref name="value"/> is a valid flag string; otherwise <see cref="RegexOptions.IgnoreCase"/>.</returns>
	internal static RegexOptions ResolveOptions(string? value)
		=> TryParseOptions(value, out RegexOptions parsed) ? parsed : DEFAULT_OPTIONS;

	/// <summary>
	/// Gets the options of a linear-time expression for an option string.
	/// </summary>
	/// <param name="options">A comma-separated list of option names, or <see langword="null"/> for the default.</param>
	/// <returns>The options the expression is built with, which are also its key in a cache.</returns>
	internal static RegexOptions LinearOptions(string? options)
		=> ResolveOptions(options) | RegexOptions.NonBacktracking | RegexOptions.CultureInvariant;

	/// <summary>
	/// Builds a linear-time regular expression.
	/// </summary>
	/// <param name="pattern">The regular-expression pattern.</param>
	/// <param name="options">The options from <see cref="LinearOptions(string?)"/>.</param>
	/// <returns>The expression.</returns>
	/// <exception cref="JsonLogicException">The pattern is empty, invalid, or uses a construct the linear-time engine does not support.</exception>
	internal static Regex Build(string? pattern, RegexOptions options)
	{
		if (string.IsNullOrEmpty(pattern))
		{
			throw new JsonLogicException("The regular-expression pattern must not be empty.");
		}

		try
		{
			return new Regex(pattern, options, MATCH_TIMEOUT);
		}
		catch (NotSupportedException exception)
		{
			throw new JsonLogicException($"The regular expression uses a construct the linear-time engine cannot evaluate. {exception.Message}");
		}
		catch (ArgumentException exception)
		{
			throw new JsonLogicException($"The regular expression or its options are not valid. {exception.Message}");
		}
	}

	/// <summary>
	/// Tests whether a regular expression matches anywhere in an input.
	/// </summary>
	/// <param name="regex">The expression.</param>
	/// <param name="input">The input.</param>
	/// <returns><see langword="true"/> when the expression matches.</returns>
	/// <exception cref="JsonLogicException">The match exceeded <see cref="MATCH_TIMEOUT"/>.</exception>
	internal static bool IsMatch(Regex regex, string input)
	{
		try
		{
			return regex.IsMatch(input);
		}
		catch (RegexMatchTimeoutException)
		{
			throw TimedOut();
		}
	}

	/// <summary>
	/// Finds the first match of a regular expression in an input.
	/// </summary>
	/// <param name="regex">The expression.</param>
	/// <param name="input">The input.</param>
	/// <returns>The first match, which is unsuccessful when there is none.</returns>
	/// <exception cref="JsonLogicException">The match exceeded <see cref="MATCH_TIMEOUT"/>.</exception>
	internal static Match Match(Regex regex, string input)
	{
		try
		{
			return regex.Match(input);
		}
		catch (RegexMatchTimeoutException)
		{
			throw TimedOut();
		}
	}

	/// <summary>
	/// Finds every match of a regular expression in an input.
	/// </summary>
	/// <param name="regex">The expression.</param>
	/// <param name="input">The input.</param>
	/// <returns>The matches, in order.</returns>
	/// <exception cref="JsonLogicException">A match exceeded <see cref="MATCH_TIMEOUT"/>.</exception>
	internal static List<Match> Matches(Regex regex, string input)
	{
		try
		{
			List<Match> matches = [];
			foreach (Match match in regex.Matches(input))
			{
				matches.Add(match);
			}

			return matches;
		}
		catch (RegexMatchTimeoutException)
		{
			throw TimedOut();
		}
	}

	/// <summary>
	/// Replaces every match of a regular expression in an input.
	/// </summary>
	/// <param name="regex">The expression.</param>
	/// <param name="input">The input.</param>
	/// <param name="replacement">The replacement, which may refer to groups (<c>$1</c>).</param>
	/// <returns>The input with every match replaced.</returns>
	/// <exception cref="JsonLogicException">A match exceeded <see cref="MATCH_TIMEOUT"/>, or the result is longer than <see cref="JsonLogicTextTransforms.MAX_TEXT_LENGTH"/>.</exception>
	/// <remarks>
	/// A result that cannot reach the limit, whatever the matches are, is made at once. Any other is built piece by piece and refused as
	/// soon as it is over the limit, so no text longer than twice the limit is ever made. A replacement that refers to the match (<c>$1</c>, <c>$&amp;</c>) is refused when its worst case, one copy of the longest text
	/// it can refer to for each <c>$</c>, is over the limit, before the copy is made.
	/// </remarks>
	internal static string Replace(Regex regex, string input, string replacement)
	{
		int references = replacement.AsSpan().Count('$');
		bool refersToTheInput = references > 0
			&& (replacement.Contains("$`", StringComparison.Ordinal) || replacement.Contains("$'", StringComparison.Ordinal) || replacement.Contains("$_", StringComparison.Ordinal));
		long length = input.Length;
		long largest = refersToTheInput
			? length + ((length + 1) * (replacement.Length + (references * length)))
			: length + ((length + 1) * replacement.Length) + (references * length);
		if (largest <= JsonLogicTextTransforms.MAX_TEXT_LENGTH)
		{
			// Whatever the matches are, the result cannot be over the limit, so the replacement needs no watching.
			return ReplaceUnwatched(regex, input, replacement);
		}

		long produced = 0;
		int copied = 0;

		string Expand(Match match)
		{
			produced += match.Index - copied;
			copied = match.Index + match.Length;
			long reach = refersToTheInput ? input.Length : match.Length;
			if (replacement.Length + (references * reach) > JsonLogicTextTransforms.MAX_TEXT_LENGTH)
			{
				throw TooLong();
			}

			string expanded = references == 0 ? replacement : match.Result(replacement);
			produced += expanded.Length;
			return produced > JsonLogicTextTransforms.MAX_TEXT_LENGTH ? throw TooLong() : expanded;
		}

		try
		{
			string result = regex.Replace(input, Expand);
			return result.Length > JsonLogicTextTransforms.MAX_TEXT_LENGTH ? throw TooLong() : result;
		}
		catch (RegexMatchTimeoutException)
		{
			throw TimedOut();
		}
	}

	/// <summary>
	/// Tests whether a backtracking regular expression matches an input, abandoning the match after <see cref="MATCH_TIMEOUT"/>.
	/// </summary>
	/// <param name="input">The input.</param>
	/// <param name="pattern">The pattern.</param>
	/// <param name="options">The options.</param>
	/// <returns><see langword="true"/> when the pattern matches.</returns>
	/// <exception cref="JsonLogicException">The match exceeded <see cref="MATCH_TIMEOUT"/>, or the pattern is not valid.</exception>
	/// <remarks>
	/// This keeps the backtracking engine of the regex match operator (<c>~=</c>), so every pattern that worked before still works, and
	/// only adds the time limit.
	/// </remarks>
	internal static bool IsMatchBacktracking(string input, string pattern, RegexOptions options)
	{
		try
		{
			return Regex.IsMatch(input, pattern, options, MATCH_TIMEOUT);
		}
		catch (RegexMatchTimeoutException)
		{
			throw TimedOut();
		}
		catch (ArgumentException exception)
		{
			throw new JsonLogicException($"The regular expression or its options are not valid. {exception.Message}");
		}
	}

	private static string ReplaceUnwatched(Regex regex, string input, string replacement)
	{
		try
		{
			return regex.Replace(input, replacement);
		}
		catch (RegexMatchTimeoutException)
		{
			throw TimedOut();
		}
	}

	private static JsonLogicException TooLong()
		=> LogicErrors.Limit($"The replaced text is longer than the limit of {JsonLogicTextTransforms.MAX_TEXT_LENGTH} characters.");

	private static JsonLogicException TimedOut()
		=> LogicErrors.Limit($"The regular expression did not finish within {MATCH_TIMEOUT.TotalSeconds:0.#} second(s).");
}
