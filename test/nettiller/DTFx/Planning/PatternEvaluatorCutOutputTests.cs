// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Planning;

/// <summary>
/// Table tests of the rule that output cut at the worker's limit is never judged from what is left: a match in a prefix is not a match in the whole
/// for a pattern that also matches where the text was cut (<c>$</c>, <c>\b</c>, <c>\z</c>, a lookahead) or that can match the line break which joins two
/// results of a batch, so no verdict, definite or not, may rest on it.
/// </summary>
/// <remarks>
/// The tests compare the evaluator's answer for a prefix of a device's text with the truth, the answer for the whole text, at every cut point.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PatternEvaluatorCutOutputTests
{
	// What the device really prints (the second NTP server is 10.0.0.12), and where the worker cut it: after "10.0.0.1", inside the address.
	private const string FULL = "hostname r1\nntp server 10.0.0.12\nntp server 10.0.0.2\ninterface Gi0/1\n shutdown\n";
	private const string CUT = "hostname r1\nntp server 10.0.0.1";

	/// <summary>Patterns of every kind that a verification or a guard can carry, each with what makes it dangerous on a cut text.</summary>
	public static TheoryData<string, string> Patterns => new()
	{
		{ @"ntp server 10\.0\.0\.1$", "line end" },
		{ @"ntp server 10\.0\.0\.1\r?$", "line end with an optional carriage return" },
		{ @"^ntp server 10\.0\.0\.1$", "whole line" },
		{ @"10\.0\.0\.1\b", "word boundary" },
		{ @"10\.0\.0\.1\B", "non-word boundary" },
		{ @"10\.0\.0\.1\z", "end of text" },
		{ @"10\.0\.0\.1\Z", "end of text or before a final line break" },
		{ @"(?m)10\.0\.0\.1$", "inline multiline" },
		{ @"ntp server 10\.0\.0\.1(?=\d)", "lookahead (not supported by the linear-time engine)" },
		{ @"ntp server 10\.0\.0\.1(?!\d)", "negative lookahead (not supported by the linear-time engine)" },
		{ @"ntp server 10\.0\.0\.1\s", "white space, which matches the line break that joins two results" },
		{ @"ntp server 10\.0\.0\.1\nntp", "a line break inside the pattern" },
		{ @"ntp server 10\.0\.0\.1[^0-9]", "a negated class, which matches a line break" },
		{ @"ntp server 10\.0\.0\.1\W", "a non-word character, which matches a line break" },
		{ @"ntp server 10\.0\.0\.1\D", "a non-digit, which matches a line break" },
		{ @"ntp server 10\.0\.0\.1(\n|$)", "a line break or the end" },
		{ @"ntp server 10\.0\.0\.1(?:\d*)$", "digits then the end" },
		{ @"hostname r1", "a literal that lies fully inside what is left" },
		{ @"^hostname r1$", "a whole line that lies fully inside what is left" },
		{ @"ntp server", "a prefix literal" },
		{ @"snmp-server", "a literal that is not there at all" },
	};

	#region The hazard

	/// <summary>
	/// Verifies the scenario of the finding: the device printed <c>ntp server 10.0.0.12</c> and the worker cut it to <c>ntp server 10.0.0.1</c>. A pattern that
	/// ends in <c>$</c> does not match the real text, but it matches the cut one, so an evaluator that took the cut for the whole would call an unapplied
	/// change applied. The check refuses to judge instead.
	/// </summary>
	[Fact]
	public void Evaluate_AnchoredPatternThatMatchesOnlyBecauseTheTextWasCut_IsNotJudged()
	{
		// Arrange
		string[] expect = [@"ntp server 10\.0\.0\.1$"];

		// Act
		PatternVerdict truth = PatternEvaluator.Evaluate(FULL, expect, null);
		PatternVerdict cutTakenForComplete = PatternEvaluator.Evaluate(CUT, expect, null);
		PatternVerdict cut = PatternEvaluator.Evaluate(CUT, expect, null, outputIncomplete: true);

		// Assert
		Assert.False(truth.Passed);
		Assert.True(cutTakenForComplete.Passed);
		Assert.False(cut.Passed);
		Assert.True(cut.Unverifiable);
	}

	/// <summary>
	/// Verifies the same scenario for a forbidden pattern: it matches the cut text only because of the cut, so it must not be a definite mismatch (which would
	/// roll back a change that is fine).
	/// </summary>
	[Fact]
	public void Evaluate_ForbiddenAnchoredPatternThatMatchesOnlyBecauseTheTextWasCut_IsNotAMismatch()
	{
		// Arrange
		string[] forbid = [@"ntp server 10\.0\.0\.1\b"];

		// Act
		PatternVerdict truth = PatternEvaluator.Evaluate(FULL, ["hostname r1"], forbid);
		PatternVerdict cut = PatternEvaluator.Evaluate(CUT, ["hostname r1"], forbid, outputIncomplete: true);

		// Assert
		Assert.False(truth.Unverifiable);
		Assert.False(cut.Passed);
		Assert.True(cut.Unverifiable);
	}

	/// <summary>
	/// Verifies the guard for the same scenario: a skip pattern that ends in <c>$</c> matches the cut text, and the verdict would be final (already applied,
	/// the change is never sent), so the guard proceeds and the activity decides on the whole output.
	/// </summary>
	[Fact]
	public void EvaluateGuard_AnchoredSkipPatternThatMatchesOnlyBecauseTheTextWasCut_DoesNotSkipTheChange()
	{
		// Arrange
		DeviceConfigGuardV2 guard = new("show running-config", SkipIfMatches: @"ntp server 10\.0\.0\.1$");

		// Act & Assert
		Assert.Equal(GuardVerdict.Proceed, PatternEvaluator.EvaluateGuard(FULL, guard));
		Assert.Equal(GuardVerdict.AlreadyApplied, PatternEvaluator.EvaluateGuard(CUT, guard));
		Assert.Equal(GuardVerdict.Proceed, PatternEvaluator.EvaluateGuard(CUT, guard, outputIncomplete: true));
	}

	/// <summary>
	/// Verifies that the line break that joins two results of a batch is not evidence either: the first result was cut, so the break is not what the device
	/// printed after its last line, and a pattern that matches white space matches across the two results.
	/// </summary>
	[Fact]
	public void Evaluate_PatternThatMatchesTheLineBreakJoiningACutResultToTheNext_IsNotJudged()
	{
		// Arrange
		string joined = string.Join('\n', "ntp server 10.0.0.1", "ntp server 10.0.0.2");
		string[] expect = [@"ntp server 10\.0\.0\.1\sntp server 10\.0\.0\.2"];

		// Act
		PatternVerdict complete = PatternEvaluator.Evaluate(joined, expect, null);
		PatternVerdict cut = PatternEvaluator.Evaluate(joined, expect, null, outputIncomplete: true);

		// Assert
		Assert.True(complete.Passed);
		Assert.False(cut.Passed);
		Assert.True(cut.Unverifiable);
	}

	#endregion

	#region Every cut point, every kind of pattern

	/// <summary>
	/// Verifies, at every cut point of the device's text, that the evaluator never reaches a verdict from a prefix that differs from the verdict for the
	/// whole text: for each expected pattern it is unverifiable, so a prefix can neither pass what the whole does not nor fail what the whole does.
	/// </summary>
	/// <param name="pattern">The pattern.</param>
	/// <param name="why">What the pattern is meant to exercise.</param>
	[Theory]
	[MemberData(nameof(Patterns))]
	public void Evaluate_ExpectedPatternOnAnyPrefix_NeverDisagreesWithTheWholeText(string pattern, string why)
	{
		// Arrange
		PatternVerdict whole = PatternEvaluator.Evaluate(FULL, [pattern], null);

		for (int length = 0; length <= FULL.Length; length++)
		{
			// Act
			PatternVerdict prefix = PatternEvaluator.Evaluate(FULL[..length], [pattern], null, outputIncomplete: true);

			// Assert
			Assert.True(prefix.Unverifiable, $"The prefix of length {length} was judged for the pattern '{pattern}' ({why}): passed {prefix.Passed}.");
			Assert.False(prefix.Passed, $"The prefix of length {length} passed for the pattern '{pattern}' ({why}), and the whole text passes: {whole.Passed}.");
		}
	}

	/// <summary>
	/// Verifies the same for a forbidden pattern at every cut point: a prefix is never a definite mismatch, whatever the whole text says.
	/// </summary>
	/// <param name="pattern">The pattern.</param>
	/// <param name="why">What the pattern is meant to exercise.</param>
	[Theory]
	[MemberData(nameof(Patterns))]
	public void Evaluate_ForbiddenPatternOnAnyPrefix_IsNeverADefiniteVerdict(string pattern, string why)
	{
		for (int length = 0; length <= FULL.Length; length++)
		{
			// Act
			PatternVerdict prefix = PatternEvaluator.Evaluate(FULL[..length], ["hostname r1"], [pattern], outputIncomplete: true);

			// Assert
			Assert.True(prefix.Unverifiable, $"The prefix of length {length} was judged with the forbidden pattern '{pattern}' ({why}).");
		}
	}

	/// <summary>
	/// Verifies the guard at every cut point: whatever the skip and the require pattern are, and whatever a prefix matches, the orchestration proceeds and
	/// leaves the decision to the applying activity.
	/// </summary>
	/// <param name="pattern">The pattern.</param>
	/// <param name="why">What the pattern is meant to exercise.</param>
	[Theory]
	[MemberData(nameof(Patterns))]
	public void EvaluateGuard_AnyPatternOnAnyPrefix_Proceeds(string pattern, string why)
	{
		// Arrange
		DeviceConfigGuardV2 skip = new("show running-config", SkipIfMatches: pattern);
		DeviceConfigGuardV2 require = new("show running-config", RequireMatches: pattern);
		DeviceConfigGuardV2 both = new("show running-config", pattern, pattern);

		for (int length = 0; length <= FULL.Length; length++)
		{
			string prefix = FULL[..length];

			// Act & Assert
			Assert.True(PatternEvaluator.EvaluateGuard(prefix, skip, outputIncomplete: true) == GuardVerdict.Proceed, $"skip '{pattern}' ({why}) at {length}");
			Assert.True(PatternEvaluator.EvaluateGuard(prefix, require, outputIncomplete: true) == GuardVerdict.Proceed, $"require '{pattern}' ({why}) at {length}");
			Assert.True(PatternEvaluator.EvaluateGuard(prefix, both, outputIncomplete: true) == GuardVerdict.Proceed, $"both '{pattern}' ({why}) at {length}");
		}
	}

	/// <summary>
	/// Verifies that complete output is untouched by all of this: the same patterns and texts give exactly the verdicts they always gave, and a guard decides.
	/// </summary>
	/// <param name="pattern">The pattern.</param>
	/// <param name="why">What the pattern is meant to exercise.</param>
	[Theory]
	[MemberData(nameof(Patterns))]
	public void Evaluate_CompleteOutput_IsJudgedAsBefore(string pattern, string why)
	{
		// Arrange
		bool matches = PatternEvaluator.TryValidate([pattern], "x", out _) && Regex.IsMatch(FULL, pattern, RegexOptions.Multiline | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

		// Act
		PatternVerdict expected = PatternEvaluator.Evaluate(FULL, [pattern], null);
		PatternVerdict forbidden = PatternEvaluator.Evaluate(FULL, [], [pattern]);
		GuardVerdict skip = PatternEvaluator.EvaluateGuard(FULL, new DeviceConfigGuardV2("show running-config", SkipIfMatches: pattern));

		// Assert
		Assert.True(expected.Passed == matches, $"expect '{pattern}' ({why})");
		Assert.False(expected.Unverifiable);
		Assert.True(forbidden.Passed == !matches, $"forbid '{pattern}' ({why})");
		Assert.False(forbidden.Unverifiable);
		Assert.True(skip == (matches ? GuardVerdict.AlreadyApplied : GuardVerdict.Proceed), $"skip '{pattern}' ({why})");
	}

	#endregion
}
