// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.RegularExpressions;

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// Builds the regular expressions of the engine with the options that never vary.
/// </summary>
/// <remarks>
/// <para>
/// Every regex the engine builds from a template uses exactly <see cref="RegexOptions.ExplicitCapture"/> and
/// <see cref="RegexOptions.CultureInvariant"/>, independent of the machine and the process configuration, and an explicit
/// match timeout. <see cref="RegexOptions.Compiled"/> is never used because it needs run-time code generation, which
/// ahead-of-time compilation does not provide.
/// </para>
/// </remarks>
internal static class RegexFactory
{
	/// <summary>
	/// The options of every regex built from a template.
	/// </summary>
	internal const RegexOptions OPTIONS = RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant;

	/// <summary>
	/// The name of the group that holds the whole match.
	/// </summary>
	internal const string WHOLE_MATCH_GROUP = "0";

	/// <summary>
	/// Builds a regex from pattern text.
	/// </summary>
	/// <param name="pattern">The pattern text.</param>
	/// <param name="matchTimeout">The match timeout, already validated.</param>
	/// <returns>The regex.</returns>
	/// <exception cref="RegexParseException">Thrown when the platform refuses the pattern.</exception>
	internal static Regex Create(string pattern, TimeSpan matchTimeout) => new(pattern, OPTIONS, matchTimeout);

	/// <summary>
	/// Builds the screening regex of a rule: the same pattern text as the extractor, run by the non-backtracking engine.
	/// </summary>
	/// <param name="pattern">The wrapped pattern text that the extractor of the rule was built from.</param>
	/// <param name="matchTimeout">The match timeout of the template, already validated.</param>
	/// <returns>The regex, whose matching time is linear in the length of the line.</returns>
	/// <exception cref="NotSupportedException">
	/// Thrown when the platform cannot build the pattern with the non-backtracking engine, for a construct that engine does
	/// not support or because the automaton would be too large.
	/// </exception>
	internal static Regex CreateScreen(string pattern, TimeSpan matchTimeout) =>
		new(pattern, OPTIONS | RegexOptions.NonBacktracking, matchTimeout);

	/// <summary>
	/// Finds the first group other than the whole match that a regex reports.
	/// </summary>
	/// <param name="regex">The regex to inspect.</param>
	/// <returns>The name of the first group other than the whole match, or <see langword="null"/> when there is none.</returns>
	internal static string? FindForeignGroup(Regex regex)
	{
		foreach (string name in regex.GetGroupNames())
		{
			if (!string.Equals(name, WHOLE_MATCH_GROUP, StringComparison.Ordinal))
			{
				return name;
			}
		}

		return null;
	}

	/// <summary>
	/// Describes why the platform refused a pattern, without quoting the pattern.
	/// </summary>
	/// <param name="exception">The exception thrown by the platform.</param>
	/// <returns>
	/// A short English description built from the error kind and the offset, for example
	/// <c>Insufficient closing parentheses at offset 3</c>.
	/// </returns>
	/// <remarks>
	/// The message of the platform quotes the whole pattern, which would break the bound on the template text that a
	/// diagnostic may carry; the error kind and offset are used instead.
	/// </remarks>
	internal static string Describe(RegexParseException exception)
	{
		string kind = exception.Error.ToString();
		StringBuilder builder = new(kind.Length + 24);
		for (int i = 0; i < kind.Length; i++)
		{
			char c = kind[i];
			if (i == 0)
			{
				_ = builder.Append(char.ToUpperInvariant(c));
			}
			else if (char.IsUpper(c))
			{
				_ = builder.Append(' ').Append(char.ToLowerInvariant(c));
			}
			else
			{
				_ = builder.Append(c);
			}
		}

		return builder.Append(" at offset ").Append(exception.Offset.ToString(CultureInfo.InvariantCulture)).ToString();
	}
}
