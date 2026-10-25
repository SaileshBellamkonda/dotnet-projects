// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Planning;

/// <summary>
/// Unit tests for <see cref="PatternEvaluator"/>: pattern validation, expectation checks, and guard decisions.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PatternEvaluatorTests
{
	private const string CONFIG = "hostname r1\nntp server 10.0.0.1\nntp server 10.0.0.2\ninterface Gi0/1\n shutdown";

	#region TryValidate

	/// <summary>
	/// Verifies that valid, empty, and absent patterns pass validation.
	/// </summary>
	[Fact]
	public void TryValidate_ValidEmptyAndNull_ReturnsTrue()
	{
		// Act & Assert
		Assert.True(PatternEvaluator.TryValidate(["^ntp server .*$", "", null, "a|b"], "test", out string? error));
		Assert.Null(error);
		Assert.True(PatternEvaluator.TryValidate(null, "test", out error));
	}

	/// <summary>
	/// Verifies that a <see langword="null"/> entry is refused when the caller does not allow it (an expected pattern: it could never match, and the verification
	/// would roll a change back that is in effect), reported by label and index, and that an empty entry (which matches any output) and the default (a guard
	/// names its optional patterns as <see langword="null"/>) still pass.
	/// </summary>
	[Fact]
	public void TryValidate_NullEntryWhenNotAllowed_IsRejectedByLabelAndIndex()
	{
		// Act
		bool refused = PatternEvaluator.TryValidate(["ok", "", null], "verification expect", out string? error, allowNullEntries: false);
		bool emptyAndNullAllowed = PatternEvaluator.TryValidate(["ok", "", null], "guard", out string? allowedError);
		bool emptyOnly = PatternEvaluator.TryValidate(["ok", ""], "verification expect", out string? emptyError, allowNullEntries: false);

		// Assert
		Assert.False(refused);
		Assert.Equal("The verification expect pattern #2 must not be null (use an empty string to accept any output).", error);
		Assert.True(emptyAndNullAllowed);
		Assert.Null(allowedError);
		Assert.True(emptyOnly);
		Assert.Null(emptyError);
	}

	/// <summary>
	/// Verifies that an invalid pattern is reported by label and index only, never by its text.
	/// </summary>
	[Fact]
	public void TryValidate_InvalidPattern_ReportsLabelAndIndexWithoutThePattern()
	{
		// Act
		bool valid = PatternEvaluator.TryValidate(["ok", "secret-(", "also-("], "verification expect", out string? error);

		// Assert
		Assert.False(valid);
		Assert.Equal("The verification expect pattern #1 is not a valid regular expression.", error);
	}

	/// <summary>
	/// Verifies that constructs the linear-time engine cannot evaluate (lookarounds, backreferences, atomic groups) are rejected up front, so that the evaluator never depends on a backtracking match that could time out.
	/// </summary>
	[Theory]
	[InlineData("ntp(?= server)")]
	[InlineData("(?<!x)ntp")]
	[InlineData("(a)\\1")]
	[InlineData("(?>a+)b")]
	public void TryValidate_UnsupportedConstruct_IsRejected(string pattern)
	{
		// Act
		bool valid = PatternEvaluator.TryValidate([pattern], "guard", out string? error);

		// Assert
		Assert.False(valid);
		Assert.Equal("The guard pattern #0 is not a valid regular expression.", error);
	}

	#endregion

	#region Evaluate

	/// <summary>
	/// Verifies that output satisfying every expected pattern passes, including anchors that need multiline matching.
	/// </summary>
	[Fact]
	public void Evaluate_AllExpectedPatternsMatch_Passes()
	{
		// Act
		PatternVerdict verdict = PatternEvaluator.Evaluate(CONFIG, ["^ntp server 10\\.0\\.0\\.2$", "^interface Gi0/1$", "shutdown"], null);

		// Assert
		Assert.True(verdict.Passed);
		Assert.Null(verdict.Reason);
	}

	/// <summary>
	/// Verifies that the first expected pattern that does not match is named by its index.
	/// </summary>
	[Fact]
	public void Evaluate_ExpectedPatternMissing_FailsWithItsIndex()
	{
		// Act
		PatternVerdict verdict = PatternEvaluator.Evaluate(CONFIG, ["hostname r1", "ntp server 10\\.9\\.9\\.9", "shutdown"], null);

		// Assert
		Assert.False(verdict.Passed);
		Assert.Equal("Expected pattern #1 did not match.", verdict.Reason);
	}

	/// <summary>
	/// Verifies that a forbidden pattern that matches fails the check with its index, and that unmatched forbidden patterns do not.
	/// </summary>
	[Fact]
	public void Evaluate_ForbiddenPattern_FailsOnlyWhenItMatches()
	{
		// Act
		PatternVerdict clean = PatternEvaluator.Evaluate(CONFIG, ["hostname r1"], ["no shutdown", "%"]);
		PatternVerdict dirty = PatternEvaluator.Evaluate(CONFIG, ["hostname r1"], ["no shutdown", "^ shutdown$"]);

		// Assert
		Assert.True(clean.Passed);
		Assert.False(dirty.Passed);
		Assert.Equal("Forbidden pattern #1 matched.", dirty.Reason);
	}

	/// <summary>
	/// Verifies that matching is case-sensitive, like the activities' guard.
	/// </summary>
	[Fact]
	public void Evaluate_IsCaseSensitive()
	{
		// Act & Assert
		Assert.False(PatternEvaluator.Evaluate(CONFIG, ["HOSTNAME r1"], null).Passed);
	}

	/// <summary>
	/// Verifies that an empty expectation list passes and that empty forbidden entries are ignored.
	/// </summary>
	[Fact]
	public void Evaluate_NoExpectationsOrEmptyForbid_Passes()
	{
		// Act & Assert
		Assert.True(PatternEvaluator.Evaluate("anything", [], null).Passed);
		Assert.True(PatternEvaluator.Evaluate("anything", [], [""]).Passed);
	}

	/// <summary>
	/// Verifies that an invalid pattern never throws from the evaluator; it simply does not match.
	/// </summary>
	[Fact]
	public void Evaluate_InvalidPattern_DoesNotThrowAndDoesNotMatch()
	{
		// Act
		PatternVerdict verdict = PatternEvaluator.Evaluate("x", ["("], null);

		// Assert
		Assert.False(verdict.Passed);
		Assert.Equal("Expected pattern #0 did not match.", verdict.Reason);
	}

	/// <summary>
	/// Verifies that a pattern that makes a backtracking engine explode (nested quantifiers on a long non-matching input) is answered, with a verdict and without a timeout, because evaluation
	/// is linear-time. A backtracking engine needs about 2^60 steps for this input and never answers, so the wait below is a ceiling that only a regression reaches, not a measurement:
	/// how long a cold first call takes (building the regular expression, JIT) depends on the machine, and a clock bound on it would be a flaky test.
	/// </summary>
	[Fact]
	public async Task Evaluate_CatastrophicPattern_IsAnsweredWithoutBacktracking()
	{
		// Arrange
		string output = new string('a', 60) + "!";

		// Act
		PatternVerdict verdict = await Task.Run(() => PatternEvaluator.Evaluate(output, ["^(a+)+$"], null), TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);
		PatternVerdict matching = PatternEvaluator.Evaluate(new string('a', 60), ["^(a+)+$"], null);

		// Assert
		Assert.False(verdict.Passed);
		Assert.True(matching.Passed);
	}

	/// <summary>
	/// Verifies that null arguments are rejected.
	/// </summary>
	[Fact]
	public void Evaluate_NullArguments_Throw()
	{
		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => PatternEvaluator.Evaluate(null!, [], null));
		Assert.Throws<ArgumentNullException>(() => PatternEvaluator.Evaluate("x", null!, null));
	}

	#endregion

	#region EvaluateGuard

	/// <summary>
	/// Verifies the guard decision table: skip is evaluated first and wins, then the requirement, then proceed.
	/// </summary>
	[Theory]
	[InlineData("ntp server 10\\.0\\.0\\.1", null, nameof(GuardVerdict.AlreadyApplied))]
	[InlineData("ntp server 10\\.0\\.0\\.1", "hostname r9", nameof(GuardVerdict.AlreadyApplied))]
	[InlineData("ntp server 10\\.9\\.9\\.9", null, nameof(GuardVerdict.Proceed))]
	[InlineData("ntp server 10\\.9\\.9\\.9", "hostname r1", nameof(GuardVerdict.Proceed))]
	[InlineData("ntp server 10\\.9\\.9\\.9", "hostname r9", nameof(GuardVerdict.PreconditionFailed))]
	[InlineData(null, "hostname r9", nameof(GuardVerdict.PreconditionFailed))]
	[InlineData(null, "hostname r1", nameof(GuardVerdict.Proceed))]
	[InlineData("", "", nameof(GuardVerdict.Proceed))]
	[InlineData(null, null, nameof(GuardVerdict.Proceed))]
	public void EvaluateGuard_DecisionTable_MatchesTheActivityOrder(string? skipIfMatches, string? requireMatches, string expected)
	{
		// Arrange
		DeviceConfigGuardV2 guard = new("show running-config", skipIfMatches, requireMatches);

		// Act & Assert
		Assert.Equal(expected, PatternEvaluator.EvaluateGuard(CONFIG, guard).ToString());
	}

	#endregion

	#region Incomplete output

	/// <summary>
	/// Verifies that a forbidden pattern that matches what is left of a cut output is NOT a definite mismatch either: a match in what is left is not a match in
	/// the whole when the pattern also matches where the text was cut (see <c>PatternEvaluatorCutOutputTests</c>), so it is unverifiable, like every other verdict.
	/// </summary>
	[Fact]
	public void Evaluate_IncompleteOutputWithAForbiddenMatch_IsNotJudged()
	{
		// Act
		PatternVerdict verdict = PatternEvaluator.Evaluate(CONFIG, ["hostname r1"], ["interface Gi0/1"], outputIncomplete: true);

		// Assert
		Assert.False(verdict.Passed);
		Assert.True(verdict.Unverifiable);
		Assert.DoesNotContain("interface", verdict.Reason, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an expected pattern that is absent from a cut output is unverifiable (it may lie beyond the cut), never a plain mismatch.
	/// </summary>
	[Fact]
	public void Evaluate_IncompleteOutputWithAnExpectedPatternMissing_IsUnverifiable()
	{
		// Act
		PatternVerdict verdict = PatternEvaluator.Evaluate(CONFIG, ["hostname r1", "snmp-server"], null, outputIncomplete: true);

		// Assert
		Assert.False(verdict.Passed);
		Assert.True(verdict.Unverifiable);
		Assert.DoesNotContain("snmp-server", verdict.Reason, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that forbidden patterns that found nothing in a cut output do not make it pass, since one may match beyond the cut.
	/// </summary>
	[Theory]
	[InlineData("shutdown-not-here")]
	[InlineData("no such line")]
	public void Evaluate_IncompleteOutputWhereNoForbiddenPatternMatched_IsUnverifiableNotAPass(string forbidden)
	{
		// Act
		PatternVerdict verdict = PatternEvaluator.Evaluate(CONFIG, ["hostname r1"], [forbidden], outputIncomplete: true);

		// Assert
		Assert.False(verdict.Passed);
		Assert.True(verdict.Unverifiable);
	}

	/// <summary>
	/// Verifies that a cut output does not pass when every expected pattern matched what is left and nothing is forbidden: the match may be one that the cut
	/// created (a pattern that ends in <c>$</c> matches a line that goes on beyond the cut), so it is unverifiable too.
	/// </summary>
	[Fact]
	public void Evaluate_IncompleteOutputWhereEveryExpectedPatternMatchedAndNothingIsForbidden_IsNotJudged()
	{
		// Act
		PatternVerdict none = PatternEvaluator.Evaluate(CONFIG, ["hostname r1", "ntp server 10\\.0\\.0\\.2"], null, outputIncomplete: true);
		PatternVerdict empty = PatternEvaluator.Evaluate(CONFIG, ["hostname r1"], ["", ""], outputIncomplete: true);

		// Assert
		Assert.False(none.Passed);
		Assert.True(none.Unverifiable);
		Assert.False(empty.Passed);
		Assert.True(empty.Unverifiable);
	}

	/// <summary>
	/// Verifies the one verdict a cut output still has: a check with no pattern to judge passes, because no text can change it (empty expected patterns match
	/// any text, and empty forbidden patterns are skipped).
	/// </summary>
	[Fact]
	public void Evaluate_IncompleteOutputWithNoPatternToJudge_Passes()
	{
		// Act
		PatternVerdict noPatterns = PatternEvaluator.Evaluate(CONFIG, [], null, outputIncomplete: true);
		PatternVerdict onlyEmpty = PatternEvaluator.Evaluate(CONFIG, ["", ""], ["", null!], outputIncomplete: true);

		// Assert
		Assert.True(noPatterns.Passed);
		Assert.False(noPatterns.Unverifiable);
		Assert.True(onlyEmpty.Passed);
		Assert.False(onlyEmpty.Unverifiable);
	}

	/// <summary>
	/// Verifies that the flag changes nothing for output that is complete: the same inputs give the same verdicts as before the flag existed.
	/// </summary>
	[Fact]
	public void Evaluate_CompleteOutput_KeepsTheOriginalVerdicts()
	{
		// Act & Assert
		Assert.False(PatternEvaluator.Evaluate(CONFIG, ["snmp-server"], null).Unverifiable);
		Assert.False(PatternEvaluator.Evaluate(CONFIG, ["snmp-server"], null, outputIncomplete: false).Passed);
		Assert.True(PatternEvaluator.Evaluate(CONFIG, ["hostname r1"], ["nothing"], outputIncomplete: false).Passed);
	}

	/// <summary>
	/// Verifies that a cut guard output decides nothing in the orchestration, in either direction: it can neither fail the precondition (the pattern may lie
	/// beyond the cut) nor end the push as already applied (a skip pattern that ends in <c>$</c> also matches where the text was cut, and that verdict is
	/// final). The applying activity repeats the guard over the full output and decides there.
	/// </summary>
	[Theory]
	[InlineData("ntp server 10\\.9\\.9\\.9", "hostname r9")]
	[InlineData(null, "hostname r9")]
	[InlineData("ntp server 10\\.0\\.0\\.1", "hostname r9")]
	[InlineData("ntp server 10\\.0\\.0\\.1", null)]
	[InlineData("ntp server 10\\.0\\.0\\.2$", "hostname r1")]
	[InlineData(null, "hostname r1")]
	public void EvaluateGuard_IncompleteOutput_NeverDecides(string? skipIfMatches, string? requireMatches)
	{
		// Arrange
		DeviceConfigGuardV2 guard = new("show running-config", skipIfMatches, requireMatches);

		// Act & Assert
		Assert.Equal(GuardVerdict.Proceed, PatternEvaluator.EvaluateGuard(CONFIG, guard, outputIncomplete: true));
	}

	#endregion
}
