// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Expressions.Testing;

namespace GoldBull.Lode.Expressions;

/// <summary>
/// The syntax and operators of expressions.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class ExpressionTests
{
	/// <summary>Operators bind and group as the chapter says.</summary>
	/// <param name="expression">The expression.</param>
	/// <param name="expected">The value, written as data.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EXPR-001")]
	[Trait("Category", "Pending")]
	[InlineData("1 + 2 * 3", "7")]
	[InlineData("(1 + 2) * 3", "9")]
	[InlineData("10 - 4 - 3", "3")]
	[InlineData("true || false && false", "true")]
	[InlineData("false ? 1 : true ? 2 : 3", "2")]
	[InlineData("null ?? null ?? 4", "4")]
	public Task Evaluate_ShouldFollowPrecedence(string expression, string expected)
		=> Evaluation.AssertValueAsync(expression, expected);

	/// <summary>A minus between blanks subtracts, one inside a name stays, one before a digit is a sign.</summary>
	/// <param name="document">The document.</param>
	/// <param name="expected">The data.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EXPR-002")]
	[Trait("Category", "Pending")]
	[InlineData("a: 5\nb: 2\na-b: 9\nx: (a - b)\ny: (a-b)\nz: (-1)\nw: (-a)", "a: 5\nb: 2\na-b: 9\nx: 3\ny: 9\nz: -1\nw: -5")]
	public Task Evaluate_ShouldTellAMinusFromAName(string document, string expected)
		=> Evaluation.AssertDataAsync(document, expected);

	/// <summary>A binary minus has space on each side.</summary>
	/// <param name="document">The document.</param>
	/// <param name="column">The expected column.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EXPR-002")]
	[InlineData("v: (a -b)", 7)]
	[InlineData("a: (x -1)", 7)]
	[InlineData("a: (x -y)", 7)]
	[InlineData("a: ([1]- 1)", 8)]
	[InlineData("a: ([1] -1)", 9)]
	public Task Evaluate_ShouldRefuseABinaryMinusWithoutSpace(string document, int column)
		=> Evaluation.AssertErrorAsync(document, "GBLD0208", 1, column);

	/// <summary>A time and a date are one token in an expression.</summary>
	/// <param name="expression">The expression.</param>
	/// <param name="expected">The value, written as data.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EXPR-003")]
	[Trait("Category", "Pending")]
	[InlineData("true ? 10:00:00 : 12:00:00", "10:00:00")]
	[InlineData("2026-12-12 == 2026-12-12", "true")]
	public Task Evaluate_ShouldReadTheLongestToken(string expression, string expected)
		=> Evaluation.AssertValueAsync(expression, expected);

	/// <summary>A lexical error inside an expression is reported once, and alone.</summary>
	/// <param name="document">The document.</param>
	/// <param name="column">The expected column.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EXPR-003")]
	[InlineData("a: (x - ^)", 9)]
	[InlineData("a: (x ^)", 7)]
	[InlineData("a: (^)", 5)]
	public Task Evaluate_ShouldReportALexicalErrorInAnExpressionOnce(string document, int column)
		=> Evaluation.AssertErrorAsync(document, "GBLD0101", 1, column);

	/// <summary>A computation in a list or map needs its own parentheses.</summary>
	/// <param name="document">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EXPR-004")]
	[InlineData("v: 1 + 2", 1, 6)]
	[InlineData("v: @T([1 + 2])", 1, 10)]
	public Task Evaluate_ShouldRefuseAnOperatorWhereAValueStands(string document, int line, int column)
		=> Evaluation.AssertErrorAsync(document, "GBLD0203", line, column);

	/// <summary>A map in a tag payload holds values, and a parenthesized one computes.</summary>
	/// <param name="document">The document.</param>
	/// <param name="expected">The data.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EXPR-004")]
	[Trait("Category", "Pending")]
	[InlineData("v: @C({r: (1 + 2)})", "v: @C({r: 3})")]
	public Task Evaluate_ShouldReadAnExpressionInATagPayload(string document, string expected)
		=> Evaluation.AssertDataAsync(document, expected);

	/// <summary>Integer and Number arithmetic keeps digits.</summary>
	/// <param name="expression">The expression.</param>
	/// <param name="expected">The value, written as data.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EXPR-005")]
	[Trait("Category", "Pending")]
	[InlineData("7 / 2", "3")]
	[InlineData("-7 / 2", "-3")]
	[InlineData("-7 % 2", "-1")]
	[InlineData("7 % -2", "1")]
	[InlineData("1 + 1.5", "2.5")]
	[InlineData("1.20 + 1.3", "2.50")]
	[InlineData("1.5 * 1.5", "2.25")]
	[InlineData("5.5 % 2", "1.5")]
	[InlineData("99999999999999999999 * 99999999999999999999", "9999999999999999999800000000000000000001")]
	public Task Evaluate_ShouldComputeNumbers(string expression, string expected)
		=> Evaluation.AssertValueAsync(expression, expected);

	/// <summary>A quotient that does not end has 34 significant digits, half to even.</summary>
	/// <param name="expression">The expression.</param>
	/// <param name="expected">The value, written as data.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EXPR-006")]
	[Trait("Category", "Pending")]
	[InlineData("1.0 / 3", "0.3333333333333333333333333333333333")]
	[InlineData("2.0 / 3", "0.6666666666666666666666666666666667")]
	public Task Evaluate_ShouldRoundAnEndlessQuotient(string expression, string expected)
		=> Evaluation.AssertValueAsync(expression, expected);

	/// <summary>The plus operator joins.</summary>
	/// <param name="expression">The expression.</param>
	/// <param name="expected">The value, written as data.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EXPR-007")]
	[Trait("Category", "Pending")]
	[InlineData("\"a\" + \"b\"", "\"ab\"")]
	[InlineData("[1] + [2]", "[1, 2]")]
	public Task Evaluate_ShouldJoinStringsAndLists(string expression, string expected)
		=> Evaluation.AssertValueAsync(expression, expected);

	/// <summary>Durations add and scale, and timestamps keep their offset.</summary>
	/// <param name="expression">The expression.</param>
	/// <param name="expected">The value, written as data.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EXPR-008")]
	[Trait("Category", "Pending")]
	[InlineData("1h + 30min", "1h30min")]
	[InlineData("1h - 2h", "-1h")]
	[InlineData("10s * 3", "30s")]
	[InlineData("3 * 10s", "30s")]
	[InlineData("1min / 2", "30s")]
	[InlineData("1min / 30s", "2")]
	[InlineData("-(5s)", "-5s")]
	[InlineData("2026-12-12T09:00:00+02:00 + 1h", "2026-12-12T10:00:00+02:00")]
	[InlineData("2026-12-12T10:00:00Z - 2026-12-12T09:00:00Z", "1h")]
	public Task Evaluate_ShouldComputeDurationsAndTimestamps(string expression, string expected)
		=> Evaluation.AssertValueAsync(expression, expected);

	/// <summary>An arithmetic error stands at its operator.</summary>
	/// <param name="expression">The expression.</param>
	/// <param name="column">The column of the operator.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EXPR-009")]
	[Trait("Category", "Pending")]
	[InlineData("1 / 0", 7)]
	[InlineData("1 % 0", 7)]
	[InlineData("1.0 / 0", 9)]
	[InlineData("1s / 0", 8)]
	[InlineData("1s * 0.00000001", 8)]
	[InlineData("10000000d * 10000000", 15)]
	[InlineData("9999-12-31T23:00:00Z + 2h", 26)]
	public Task Evaluate_ShouldReportAnArithmeticError(string expression, int column)
		=> Evaluation.AssertErrorAsync("v: (" + expression + ")", "GBLD0407", 1, column);

	/// <summary>An operator that does not apply stands at the operator.</summary>
	/// <param name="expression">The expression.</param>
	/// <param name="column">The column of the operator.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EXPR-010")]
	[Trait("Category", "Pending")]
	[InlineData("1 + \"a\"", 7)]
	[InlineData("@f64(\"inf\") + 1", 17)]
	[InlineData("true + true", 10)]
	[InlineData("!1", 5)]
	[InlineData("-\"a\"", 5)]
	[InlineData("1 && true", 7)]
	[InlineData("1 ? 2 : 3", 7)]
	[InlineData("\"a\" < 1", 9)]
	[InlineData("@f64(\"inf\") < 1", 17)]
	[InlineData("1s + 1", 8)]
	public Task Evaluate_ShouldRefuseAnOperatorOfAnotherKind(string expression, int column)
		=> Evaluation.AssertErrorAsync("v: (" + expression + ")", "GBLD0403", 1, column);

	/// <summary>A branch that is skipped has no error.</summary>
	/// <param name="expression">The expression.</param>
	/// <param name="expected">The value, written as data.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EXPR-011")]
	[Trait("Category", "Pending")]
	[InlineData("false && (1 / 0 == 1)", "false")]
	[InlineData("true || (1 / 0 == 1)", "true")]
	[InlineData("1 ?? (1 / 0)", "1")]
	[InlineData("true ? 1 : 1 / 0", "1")]
	public Task Evaluate_ShouldEvaluateOnlyWhatIsNeeded(string expression, string expected)
		=> Evaluation.AssertValueAsync(expression, expected);

	/// <summary>Equality is that of the data model, order compares what is measured.</summary>
	/// <param name="expression">The expression.</param>
	/// <param name="expected">The value, written as data.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EXPR-012")]
	[Trait("Category", "Pending")]
	[InlineData("1 == 1.0", "false")]
	[InlineData("19.9 == 19.90", "false")]
	[InlineData("1 != \"1\"", "true")]
	[InlineData("1 <= 1.0", "true")]
	[InlineData("1 >= 1.0", "true")]
	[InlineData("\"a\" < \"b\"", "true")]
	[InlineData("1h > 59min", "true")]
	[InlineData("2026-12-12T10:00:00+01:00 <= 2026-12-12T09:00:00Z", "true")]
	public Task Evaluate_ShouldTellEqualityFromOrder(string expression, string expected)
		=> Evaluation.AssertValueAsync(expression, expected);

	/// <summary>A pattern matches anywhere in the string.</summary>
	/// <param name="expression">The expression.</param>
	/// <param name="expected">The value, written as data.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EXPR-013")]
	[Trait("Category", "Pending")]
	[InlineData("\"abc\" =~ \"b\"", "true")]
	[InlineData("\"abc\" =~ \"^b\"", "false")]
	public Task Evaluate_ShouldMatchAPatternAnywhere(string expression, string expected)
		=> Evaluation.AssertValueAsync(expression, expected);

	/// <summary>A pattern that the engine refuses is invalid.</summary>
	/// <param name="expression">The expression.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EXPR-014")]
	[Trait("Category", "Pending")]
	[InlineData("\"a\" =~ \"(\"")]
	[InlineData("\"a\" =~ r#\"(a)\\1\"#")]
	[InlineData("\"a\" =~ \"(?=a)\"")]
	public Task Evaluate_ShouldRefuseAnInvalidPattern(string expression)
		=> Evaluation.AssertCodeAsync("v: (" + expression + ")", "GBLD0412");

	/// <summary>Interpolation writes the text of each value.</summary>
	/// <param name="expression">The expression.</param>
	/// <param name="expected">The value, written as data.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EXPR-015")]
	[Trait("Category", "Pending")]
	[InlineData("t\"${\"a\"}-${true}-${2}-${1.50}-${90min}-${2026-12-12}-\\$${1}$\"", "\"a-true-2-1.50-1h30min-2026-12-12-$1$\"")]
	public Task Evaluate_ShouldInterpolateEveryKindWithText(string expression, string expected)
		=> Evaluation.AssertValueAsync(expression, expected);

	/// <summary>A value without text cannot be interpolated.</summary>
	/// <param name="expression">The expression.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EXPR-016")]
	[Trait("Category", "Pending")]
	[InlineData("t\"${null}\"")]
	[InlineData("t\"${[1]}\"")]
	[InlineData("t\"${b\"\"}\"")]
	[InlineData("t\"${@f64(\"nan\")}\"")]
	[InlineData("t\"${@T}\"")]
	public Task Evaluate_ShouldRefuseToInterpolateAValueWithoutText(string expression)
		=> Evaluation.AssertCodeAsync("v: (" + expression + ")", "GBLD0403");

	/// <summary>A plain string keeps its characters.</summary>
	/// <param name="expression">The expression.</param>
	/// <param name="expected">The value, written as data.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EXPR-017")]
	[InlineData("\"${x}\"", "\"${x}\"")]
	public Task Evaluate_ShouldNotInterpolateAPlainString(string expression, string expected)
		=> Evaluation.AssertValueAsync(expression, expected);

	/// <summary>A comprehension maps and filters.</summary>
	/// <param name="expression">The expression.</param>
	/// <param name="expected">The value, written as data.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EXPR-018")]
	[Trait("Category", "Pending")]
	[InlineData("[for p in [8000, 8001, 9000] if p < 9000: {port: p}]", "[{port: 8000}, {port: 8001}]")]
	[InlineData("[for x in []: x]", "[]")]
	public Task Evaluate_ShouldBuildAListFromAList(string expression, string expected)
		=> Evaluation.AssertValueAsync(expression, expected);

	/// <summary>A comprehension walks a list and filters by a Boolean.</summary>
	/// <param name="expression">The expression.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EXPR-019")]
	[Trait("Category", "Pending")]
	[InlineData("[for x in {a: 1}: x]")]
	[InlineData("[for x in [1] if x: x]")]
	public Task Evaluate_ShouldRefuseAComprehensionOverAnotherKind(string expression)
		=> Evaluation.AssertCodeAsync("v: (" + expression + ")", "GBLD0403");
}
