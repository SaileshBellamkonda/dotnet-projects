// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.JmesPath;

/// <summary>
/// Tests the evaluation of the community operators: arithmetic, variables, the root and string ordering.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EvaluatorExtensionTests
{
	private const string DOCUMENT = """{"a":10,"s":"x","k":2,"l":[1,2]}""";

	private static string Run(string expression)
		=> JmesPathExpression.Parse(expression).EvaluateJson(DOCUMENT);

	[Theory]
	[InlineData("`1e20` + `0`", "1E+20")]
	[InlineData("`-0.0` + `0`", "0")]
	[InlineData("-`0`", "0")]
	[InlineData("`123456789012` * `1000000`", "1.23456789012E+17")]
	[InlineData("`9007199254740992` + `0`", "9007199254740992")]
	[InlineData("`10` / `4`", "2.5")]
	[InlineData("`1e-7` + `0`", "1E-07")]
	[InlineData("+`1.50`", "1.5")]
	[InlineData("+s", "null")]
	[InlineData("l + `1`", "null")]
	public void Arithmetic_ShouldWriteAComputedNumberShortest(string expression, string expected)
	{
		Assert.Equal(expected, Run(expression));
	}

	[Theory]
	[InlineData("`1` / `1e400`")]
	[InlineData("`1e400` * `0`")]
	[InlineData("-`1e400`")]
	[InlineData("a // `-0.0`")]
	public void Arithmetic_ThatLeavesTheRangeOfANumber_ShouldBeRefused(string expression)
	{
		JmesPathException error = Assert.Throws<JmesPathException>(() => Run(expression));

		Assert.Equal(JmesPathErrorType.NotANumber, error.ErrorType);
	}

	[Theory]
	[InlineData("let $a = `1` in let $b = $a in $b", "1")]
	[InlineData("let $a = a in l[*].[$a, @]", "[[10,1],[10,2]]")]
	[InlineData("l[*].[$.k, @]", "[[2,1],[2,2]]")]
	[InlineData("l | [$.a, @]", "[10,[1,2]]")]
	[InlineData("let $v = zz in $v", "null")]
	[InlineData("a == a == `true`", "true")]
	[InlineData("'a' < 'b' && 'b' <= 'b'", "true")]
	[InlineData("s < a", "null")]
	public void VariablesRootAndComparisons_ShouldEvaluate(string expression, string expected)
	{
		Assert.Equal(expected, Run(expression));
	}
}
