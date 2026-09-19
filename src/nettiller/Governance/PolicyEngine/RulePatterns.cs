// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.NetTiller.Governance.PolicyEngine;

/// <summary>
/// The one place where the patterns of the rules are checked and compiled, for the validation of the options and for the rule set alike, so that the two agree on what a pattern may be and on what is said when it may not.
/// </summary>
/// <remarks>
/// <para>
/// A pattern runs on the linear-time engine, with the invariant culture, and a construct that only a backtracking engine can run is refused: there is no fallback to that engine. The messages of every fault are fixed text that never repeats the pattern,
/// and no inner exception is chained for the same reason (the parser quotes the pattern in its message).
/// </para>
/// </remarks>
internal static class RulePatterns
{
	/// <summary>The message of a pattern that is null, empty or white space.</summary>
	internal const string BLANK_MESSAGE = "A policy rule pattern is null, empty or white space.";

	/// <summary>The message of a pattern that is not a regular expression.</summary>
	internal const string INVALID_MESSAGE = "A policy rule pattern is not a valid regular expression.";

	/// <summary>The message of a pattern that the linear-time engine cannot run.</summary>
	internal const string NOT_LINEAR_TIME_MESSAGE = "A policy rule pattern uses a construct that the linear-time regular expression engine cannot run. A lookaround, a back reference, an atomic group or a conditional is not allowed.";

	/// <summary>Gets the options a pattern is compiled with.</summary>
	/// <param name="ignoreCase">Whether the pattern ignores case.</param>
	/// <returns>The linear-time engine, the invariant culture, and the case option.</returns>
	internal static RegexOptions OptionsFor(bool ignoreCase) => ignoreCase
		? RegexOptions.NonBacktracking | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase
		: RegexOptions.NonBacktracking | RegexOptions.CultureInvariant;

	/// <summary>Checks a pattern and compiles it.</summary>
	/// <param name="pattern">The pattern.</param>
	/// <param name="maxLength">The longest pattern that is accepted, in characters.</param>
	/// <param name="ignoreCase">Whether the pattern ignores case.</param>
	/// <param name="timeout">The backstop time of one match.</param>
	/// <param name="regex">The compiled pattern, or <see langword="null"/> when the pattern has a fault.</param>
	/// <returns>The fault of the pattern, or <see cref="PatternFault.None"/>.</returns>
	internal static PatternFault Compile(string? pattern, int maxLength, bool ignoreCase, TimeSpan timeout, out Regex? regex)
	{
		regex = null;
		if (string.IsNullOrWhiteSpace(pattern))
		{
			return PatternFault.Blank;
		}

		if (pattern.Length > maxLength)
		{
			return PatternFault.TooLong;
		}

		try
		{
			regex = new Regex(pattern, OptionsFor(ignoreCase), timeout);
			return PatternFault.None;
		}
		catch (NotSupportedException)
		{
			// The linear-time engine refuses a construct that only backtracking can run.
			return PatternFault.NotLinearTime;
		}
		catch (ArgumentException)
		{
			// The parser's exception quotes the pattern, so it is neither chained nor repeated.
			return PatternFault.Invalid;
		}
	}
}
