// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

/// <summary>
/// Evaluates guard and verification patterns against command output, with the semantics of the activities.
/// </summary>
/// <remarks>
/// <para>
/// Patterns are regular expressions evaluated case-sensitively with <see cref="RegexOptions.Multiline"/>,
/// <see cref="RegexOptions.CultureInvariant"/>, and <see cref="RegexOptions.NonBacktracking"/>. The linear-time engine
/// is chosen on purpose: the evaluator runs inside orchestration bodies, and a body must reach the same decision on every
/// replay, which a backtracking match that can hit a timeout cannot guarantee. Whether a pattern matches is the same as
/// for the activities' guard (which use the backtracking engine) for every construct the linear-time engine supports;
/// backreferences, lookarounds, atomic groups, balancing groups, and conditionals are not supported and are rejected by
/// <see cref="TryValidate"/>.
/// </para>
/// <para>
/// Output that was cut at the worker's limit is never judged from what is left: see <see cref="Evaluate"/> and <see cref="EvaluateGuard"/>.
/// </para>
/// <para>
/// The evaluator never throws for a bad pattern. Call <see cref="TryValidate"/> on the input first, so that an invalid
/// or unsupported pattern fails the orchestration before anything is scheduled instead of failing a device late.
/// </para>
/// </remarks>
internal static class PatternEvaluator
{
	private const RegexOptions OPTIONS = RegexOptions.Multiline | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;

	/// <summary>
	/// Checks that every pattern is a valid regular expression.
	/// </summary>
	/// <param name="patterns">The patterns to check. <see langword="null"/> and empty entries are skipped, unless <paramref name="allowNullEntries"/> is <see langword="false"/>.</param>
	/// <param name="description">A label for the error message, for example <c>verify expect</c>.</param>
	/// <param name="error">Receives a message naming the label and the index of the first invalid, unsupported, or (when not allowed) <see langword="null"/> pattern, without the pattern text.</param>
	/// <param name="allowNullEntries">
	/// Whether a <see langword="null"/> entry is acceptable. A guard names its optional patterns as <see langword="null"/> and a forbidden pattern that is <see langword="null"/> is skipped,
	/// so both allow it; an <em>expected</em> pattern must be present (an empty one matches any text, a <see langword="null"/> one has no meaning and would never match, which would roll a good change back).
	/// </param>
	/// <returns><see langword="true"/> when every pattern is valid.</returns>
	public static bool TryValidate(IEnumerable<string?>? patterns, string description, [NotNullWhen(false)] out string? error, bool allowNullEntries = true)
	{
		error = null;
		if (patterns is null)
		{
			return true;
		}

		int index = 0;
		foreach (string? pattern in patterns)
		{
			if (pattern is null && !allowNullEntries)
			{
				error = string.Create(CultureInfo.InvariantCulture, $"The {description} pattern #{index} must not be null (use an empty string to accept any output).");
				return false;
			}

			if (!string.IsNullOrEmpty(pattern) && !IsValid(pattern))
			{
				error = string.Create(CultureInfo.InvariantCulture, $"The {description} pattern #{index} is not a valid regular expression.");
				return false;
			}

			index++;
		}

		return true;
	}

	/// <summary>
	/// Decides whether output satisfies every expected pattern and none of the forbidden ones.
	/// </summary>
	/// <param name="output">The combined command output.</param>
	/// <param name="expect">Patterns that must all match.</param>
	/// <param name="forbid">Patterns that must not match, or <see langword="null"/>.</param>
	/// <param name="outputIncomplete">
	/// Whether <paramref name="output"/> was cut at the worker's output limit, or holds a result whose text the batch budget dropped, so the
	/// device printed more than it holds.
	/// </param>
	/// <returns>The verdict, with the index of the first violated pattern in <see cref="PatternVerdict.Reason"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="output"/> or <paramref name="expect"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// With <paramref name="outputIncomplete"/> the check fails closed: it never reaches a verdict from the text that is left, in either direction.
	/// The absence of a match proves nothing, and neither does a match. A pattern that looks at what follows the match (<c>$</c>, <c>\z</c>, <c>\Z</c>,
	/// <c>\b</c>, <c>\B</c>) also matches at the cut, where the device text goes on with something else (a cut <c>ntp server 10.0.0.12</c> ends in
	/// <c>ntp server 10.0.0.1</c>, which <c>10\.0\.0\.1$</c> matches), and a pattern that can match a line break (<c>\s</c>, <c>\n</c>, a negated class) can match the
	/// one that joins two results of a batch, which a cut result no longer ends with. So a match in the text that is left is not a match in the
	/// full text, for a forbidden pattern (a definite mismatch that would roll a good change back) as much as for an expected one (a pass that
	/// would call an unverified change verified), and every verdict but one is <see cref="PatternVerdict.Unverifiable"/>.
	/// </para>
	/// <para>
	/// The one exception is a check with no pattern to judge (no forbidden pattern, and no expected pattern but empty ones, which match any text): it
	/// passes, because no text can change its verdict. For output that is complete the result is exactly what it always was.
	/// </para>
	/// </remarks>
	public static PatternVerdict Evaluate(string output, IReadOnlyList<string> expect, IReadOnlyList<string>? forbid, bool outputIncomplete = false)
	{
		ArgumentNullException.ThrowIfNull(output);
		ArgumentNullException.ThrowIfNull(expect);

		if (outputIncomplete)
		{
			return EvaluateIncomplete(expect, forbid);
		}

		for (int index = 0; index < expect.Count; index++)
		{
			if (!IsMatch(output, expect[index]))
			{
				return new PatternVerdict(false, string.Create(CultureInfo.InvariantCulture, $"Expected pattern #{index} did not match."));
			}
		}

		if (forbid is not null)
		{
			for (int index = 0; index < forbid.Count; index++)
			{
				if (!string.IsNullOrEmpty(forbid[index]) && IsMatch(output, forbid[index]))
				{
					return new PatternVerdict(false, string.Create(CultureInfo.InvariantCulture, $"Forbidden pattern #{index} matched."));
				}
			}
		}

		return new PatternVerdict(true, null);
	}

	/// <summary>
	/// Reaches a guard's decision from the output of its check command.
	/// </summary>
	/// <param name="output">The output of <see cref="DeviceConfigGuardV2.Command"/>.</param>
	/// <param name="guard">The guard.</param>
	/// <param name="outputIncomplete">Whether <paramref name="output"/> was cut at the worker's output limit (or its text was dropped by a batch budget).</param>
	/// <returns>
	/// For complete output: <see cref="GuardVerdict.AlreadyApplied"/> when the skip pattern matches, otherwise
	/// <see cref="GuardVerdict.PreconditionFailed"/> when a require pattern exists and does not match, otherwise
	/// <see cref="GuardVerdict.Proceed"/>; the skip pattern is evaluated first, like the activity does. For cut output always
	/// <see cref="GuardVerdict.Proceed"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="output"/> or <paramref name="guard"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The orchestration's check is an early exit, not the guard: the applying activity repeats the guard over the full, uncut output inside its
	/// own session and decides there (the skip pattern ends the push as already applied, the require pattern refuses it). A cut output therefore
	/// decides nothing here, in either direction. It cannot fail the precondition (the require pattern may match beyond the cut), and it cannot
	/// end the push as already applied either: a skip pattern that looks at what follows the match (<c>$</c>, <c>\b</c>) also matches at the cut,
	/// where the device text goes on (see <see cref="Evaluate"/>), and <see cref="GuardVerdict.AlreadyApplied"/> is final, so a change that is not
	/// in place would be skipped for good. The change proceeds to the activity, whose decision is made on the whole output.
	/// </remarks>
	public static GuardVerdict EvaluateGuard(string output, DeviceConfigGuardV2 guard, bool outputIncomplete = false)
	{
		ArgumentNullException.ThrowIfNull(output);
		ArgumentNullException.ThrowIfNull(guard);

		if (outputIncomplete)
		{
			return GuardVerdict.Proceed;
		}

		if (!string.IsNullOrEmpty(guard.SkipIfMatches) && IsMatch(output, guard.SkipIfMatches))
		{
			return GuardVerdict.AlreadyApplied;
		}

		if (!string.IsNullOrEmpty(guard.RequireMatches) && !IsMatch(output, guard.RequireMatches))
		{
			return GuardVerdict.PreconditionFailed;
		}

		return GuardVerdict.Proceed;
	}

	private static PatternVerdict EvaluateIncomplete(IReadOnlyList<string> expect, IReadOnlyList<string>? forbid)
	{
		// Nothing that is left of the text can be trusted (see Evaluate), so only a check with no pattern to judge has a verdict. An empty expected pattern
		// matches any text, and an empty forbidden pattern is skipped, exactly as they are for complete output.
		bool anyPatternToJudge = expect.Any(static pattern => !string.IsNullOrEmpty(pattern))
			|| (forbid is not null && forbid.Any(static pattern => !string.IsNullOrEmpty(pattern)));

		return anyPatternToJudge
			? new PatternVerdict(false, "The output was cut at the worker's output limit, so the patterns cannot be judged.", Unverifiable: true)
			: new PatternVerdict(true, null);
	}

	private static bool IsMatch(string output, string pattern)
	{
		try
		{
			// The linear-time engine cannot time out, so the result depends on the input and the pattern only.
			return Regex.IsMatch(output, pattern, OPTIONS, Regex.InfiniteMatchTimeout);
		}
		catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
		{
			// An invalid or unsupported pattern is reported by TryValidate; here it simply does not match.
			return false;
		}
	}

	private static bool IsValid(string pattern)
	{
		try
		{
			_ = new Regex(pattern, OPTIONS, Regex.InfiniteMatchTimeout);
			return true;
		}
		catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
		{
			return false;
		}
	}
}
