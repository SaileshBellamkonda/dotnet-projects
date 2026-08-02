// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Json.Logic.Internal;

/// <summary>
/// The text transforms behind the text operators and <see cref="JsonLogicTextTransforms"/>.
/// </summary>
/// <remarks>
/// An engine passes its <see cref="RegexCache"/>; the static entry point passes none and builds an expression for each call.
/// </remarks>
internal static class TextTransforms
{
	internal static string FilterLines(string? text, TextLineMatchMode mode, string? value, string? options, bool keepMatches, RegexCache? cache)
	{
		Func<string, bool> matches = CreateLineMatcher(mode, value, options, cache);
		string input = GuardText(text);
		if (input.Length == 0)
		{
			return string.Empty;
		}

		StringBuilder builder = new(input.Length);
		bool first = true;
		foreach (string line in SplitLines(input))
		{
			if (matches(line) != keepMatches)
			{
				continue;
			}

			if (!first)
			{
				_ = builder.Append('\n');
			}

			_ = builder.Append(line);
			first = false;
		}

		return builder.ToString();
	}

	internal static string? Extract(string? text, string? pattern, int? group, string? options, RegexCache? cache)
	{
		Regex regex = GetRegex(pattern, options, cache);
		int groupNumber = ResolveGroup(regex, group);
		Match match = LogicRegex.Match(regex, GuardText(text));
		return match.Success && match.Groups[groupNumber].Success ? match.Groups[groupNumber].Value : null;
	}

	internal static List<string> ExtractAll(string? text, string? pattern, int? group, string? options, RegexCache? cache)
	{
		Regex regex = GetRegex(pattern, options, cache);
		int groupNumber = ResolveGroup(regex, group);
		List<string> values = [];
		foreach (Match match in LogicRegex.Matches(regex, GuardText(text)))
		{
			if (match.Groups[groupNumber].Success)
			{
				values.Add(match.Groups[groupNumber].Value);
			}
		}

		return values;
	}

	internal static string Replace(string? text, string? pattern, string? replacement, string? options, RegexCache? cache)
	{
		if (replacement is null)
		{
			throw new JsonLogicException("The replacement must not be null.");
		}

		Regex regex = GetRegex(pattern, options, cache);
		return LogicRegex.Replace(regex, GuardText(text), replacement);
	}

	[SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase", Justification = "The text is lower-cased so that two texts that differ only in case compare equal, and the lower-case form is the documented result of the public transform.")]
	internal static string Normalize(string? text, bool trim, bool collapseWhitespace, bool ignoreCase)
	{
		string result = EnsureLength(text ?? string.Empty);
		if (collapseWhitespace)
		{
			StringBuilder builder = new(result.Length);
			bool inWhitespace = false;
			foreach (char character in result)
			{
				if (char.IsWhiteSpace(character))
				{
					if (!inWhitespace)
					{
						_ = builder.Append(' ');
					}

					inWhitespace = true;
				}
				else
				{
					_ = builder.Append(character);
					inWhitespace = false;
				}
			}

			result = builder.ToString();
		}

		if (trim)
		{
			result = result.Trim();
		}

		return ignoreCase ? result.ToLowerInvariant() : result;
	}

	internal static string? CheckLineFilter(TextLineMatchMode mode, string? value, string? options)
		=> CheckLineFilterSetup(mode, value, options) ?? (mode == TextLineMatchMode.Regex ? CheckRegexBuild(value, options) : null);

	// Everything about a line filter but whether its regular expression can be built.
	private static string? CheckLineFilterSetup(TextLineMatchMode mode, string? value, string? options)
	{
		if (!Enum.IsDefined(mode))
		{
			return $"The line match mode '{mode}' is not supported.";
		}

		if (string.IsNullOrEmpty(value))
		{
			return "The value of a line filter must not be empty.";
		}

		if (mode == TextLineMatchMode.Regex)
		{
			return CheckRegexSetup(value, options);
		}

		return TryParseComparison(options, out _) ? null : $"The options '{options}' are not valid for a literal line match; use Ordinal or OrdinalIgnoreCase.";
	}

	internal static string? CheckRegex(string? pattern, string? options)
		=> CheckRegexSetup(pattern, options) ?? CheckRegexBuild(pattern, options);

	private static string? CheckRegexSetup(string? pattern, string? options)
	{
		if (string.IsNullOrEmpty(pattern))
		{
			return "The regular-expression pattern must not be empty.";
		}

		return LogicRegex.TryParseOptions(options, out _) ? null : $"The regular-expression options '{options}' are not recognised.";
	}

	// The expression is built to see whether it can be; nothing is kept.
	private static string? CheckRegexBuild(string? pattern, string? options)
	{
		try
		{
			_ = LogicRegex.Build(pattern, LogicRegex.LinearOptions(options));
			return null;
		}
		catch (JsonLogicException exception)
		{
			return exception.Message;
		}
	}

	internal static Regex GetRegex(string? pattern, string? options, RegexCache? cache)
		=> cache is null ? LogicRegex.Build(pattern, LogicRegex.LinearOptions(options)) : cache.Get(pattern, options);

	private static Func<string, bool> CreateLineMatcher(TextLineMatchMode mode, string? value, string? options, RegexCache? cache)
	{
		if (CheckLineFilterSetup(mode, value, options) is { } problem)
		{
			throw new JsonLogicException(problem);
		}

		string literal = value!;
		if (mode == TextLineMatchMode.Regex)
		{
			Regex regex = GetRegex(literal, options, cache);
			return line => LogicRegex.IsMatch(regex, line);
		}

		_ = TryParseComparison(options, out StringComparison comparison);
		return mode switch
		{
			TextLineMatchMode.StartsWith => line => line.Trim().StartsWith(literal, comparison),
			TextLineMatchMode.EndsWith => line => line.Trim().EndsWith(literal, comparison),
			TextLineMatchMode.Contains => line => line.Trim().Contains(literal, comparison),
			_ => line => string.Equals(line.Trim(), literal, comparison),
		};
	}

	private static bool TryParseComparison(string? options, out StringComparison comparison)
	{
		if (string.IsNullOrWhiteSpace(options))
		{
			comparison = StringComparison.OrdinalIgnoreCase;
			return true;
		}

		return Enum.TryParse(options, ignoreCase: true, out comparison)
				&& comparison is StringComparison.Ordinal or StringComparison.OrdinalIgnoreCase;
	}

	private static List<string> SplitLines(string text)
	{
		List<string> lines = [];
		int start = 0;
		int index = 0;
		while (index < text.Length)
		{
			char character = text[index];
			if (character is '\r' or '\n')
			{
				lines.Add(text[start..index]);
				if (character == '\r' && index + 1 < text.Length && text[index + 1] == '\n')
				{
					index++;
				}

				start = index + 1;
			}

			index++;
		}

		lines.Add(text[start..]);
		return lines;
	}

	private static int ResolveGroup(Regex regex, int? group)
	{
		int[] numbers = regex.GetGroupNumbers();
		if (group is null)
		{
			return numbers.Length > 1 ? 1 : 0;
		}

		if (Array.IndexOf(numbers, group.Value) < 0)
		{
			throw new JsonLogicException($"The regular expression has no capture group {group.Value}.");
		}

		return group.Value;
	}

	private static string GuardText(string? text) => EnsureLength(text ?? string.Empty);

	internal static string EnsureLength(string text)
		=> text.Length > JsonLogicTextTransforms.MAX_TEXT_LENGTH
			? throw new JsonLogicException($"The text is {text.Length} characters long; the limit is {JsonLogicTextTransforms.MAX_TEXT_LENGTH}.")
			: text;
}
