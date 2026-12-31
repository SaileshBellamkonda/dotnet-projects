// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

using GoldBull.Lode.Expressions.Testing;

namespace GoldBull.Lode.Expressions;

/// <summary>
/// The standard functions.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class StandardLibraryTests
{
	/// <summary>len counts scalar values, octets, elements and entries.</summary>
	/// <param name="expression">The expression.</param>
	/// <param name="expected">The value, written as data.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-STDLIB-001")]
	[Trait("Category", "Pending")]
	[InlineData("len(\"é😀\")", "2")]
	[InlineData("len(b\"Cg==\")", "1")]
	[InlineData("len([1, 2])", "2")]
	[InlineData("len({a: 1})", "1")]
	public Task Evaluate_ShouldCountLengths(string expression, string expected)
		=> Evaluation.AssertValueAsync(expression, expected);

	/// <summary>keys keeps map order and merge replaces.</summary>
	/// <param name="expression">The expression.</param>
	/// <param name="expected">The value, written as data.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-STDLIB-002")]
	[Trait("Category", "Pending")]
	[InlineData("keys({b: 1; a: 2})", "[\"b\", \"a\"]")]
	[InlineData("merge({a: 1; b: {x: 1}}, {c: 3; b: {y: 2}})", "{a: 1; b: {y: 2}; c: 3}")]
	[InlineData("merge({a: 1})", "{a: 1}")]
	public Task Evaluate_ShouldGiveKeysAndMerge(string expression, string expected)
		=> Evaluation.AssertValueAsync(expression, expected);

	/// <summary>join and split are each other.</summary>
	/// <param name="expression">The expression.</param>
	/// <param name="expected">The value, written as data.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-STDLIB-003")]
	[Trait("Category", "Pending")]
	[InlineData("join([\"a\", \"b\"], \"-\")", "\"a-b\"")]
	[InlineData("join([], \"-\")", "\"\"")]
	[InlineData("split(\"a,,b\", \",\")", "[\"a\", \"\", \"b\"]")]
	[InlineData("split(\"ab\", \",\")", "[\"ab\"]")]
	public Task Evaluate_ShouldJoinAndSplit(string expression, string expected)
		=> Evaluation.AssertValueAsync(expression, expected);

	/// <summary>Case mapping does not depend on a culture.</summary>
	/// <param name="expression">The expression.</param>
	/// <param name="expected">The value, written as data.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-STDLIB-004")]
	[Trait("Category", "Pending")]
	[InlineData("upper(\"straße i\")", "\"STRAßE I\"")]
	[InlineData("lower(\"ÀB\")", "\"àb\"")]
	[InlineData("trim(\" \\t\\r\\n a b \\n\")", "\"a b\"")]
	public async Task Evaluate_ShouldChangeCaseAndTrim(string expression, string expected)
	{
		// Arrange
		CultureInfo.CurrentCulture = new CultureInfo("tr-TR");

		// Act and assert
		await Evaluation.AssertValueAsync(expression, expected);
	}

	/// <summary>string gives what interpolation would.</summary>
	/// <param name="expression">The expression.</param>
	/// <param name="expected">The value, written as data.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-STDLIB-005")]
	[Trait("Category", "Pending")]
	[InlineData("string(90min)", "\"1h30min\"")]
	[InlineData("string(true)", "\"true\"")]
	[InlineData("string(@ip(\"2001:DB8::1\"))", "\"2001:db8::1\"")]
	public Task Evaluate_ShouldGiveTheTextOfAValue(string expression, string expected)
		=> Evaluation.AssertValueAsync(expression, expected);

	/// <summary>An unknown function is reported also in a skipped branch.</summary>
	/// <param name="document">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-STDLIB-006")]
	[Trait("Category", "Pending")]
	[InlineData("a: (nosuch(1))", 1, 5)]
	[InlineData("a: (false ? nosuch() : 1)", 1, 13)]
	public Task Evaluate_ShouldReportAnUnknownFunction(string document, int line, int column)
		=> Evaluation.AssertErrorAsync(document, "GBLD0404", line, column);

	/// <summary>Wrong arguments are reported at the function name.</summary>
	/// <param name="expression">The expression.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-STDLIB-007")]
	[Trait("Category", "Pending")]
	[InlineData("len(1)")]
	[InlineData("len()")]
	[InlineData("upper(\"a\", \"b\")")]
	[InlineData("join([1], \"-\")")]
	[InlineData("split(\"a\", \"\")")]
	[InlineData("string(null)")]
	[InlineData("merge()")]
	public Task Evaluate_ShouldReportWrongArguments(string expression)
		=> Evaluation.AssertErrorAsync("v: (" + expression + ")", "GBLD0406", 1, 5);

	/// <summary>Functions are looked up among functions only.</summary>
	/// <param name="document">The document.</param>
	/// <param name="expected">The data.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-STDLIB-008")]
	[Trait("Category", "Pending")]
	[InlineData("len: 5\nv: (len(\"ab\"))", "len: 5\nv: 2")]
	public Task Evaluate_ShouldNotHideAFunctionWithAKey(string document, string expected)
		=> Evaluation.AssertDataAsync(document, expected);
}
