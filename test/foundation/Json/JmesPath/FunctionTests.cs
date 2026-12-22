// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.JmesPath;

/// <summary>
/// Tests the results and errors of built-in functions beyond what the case files cover.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FunctionTests
{
	private const string DOCUMENT = """{"s":"abc","z":null,"o":{"b":1}}""";

	private static string Run(string expression)
		=> JmesPathExpression.Parse(expression).EvaluateJson(DOCUMENT);

	private static JmesPathErrorType Refused(string expression)
		=> Assert.Throws<JmesPathException>(() => Run(expression)).ErrorType;

	[Theory]
	[InlineData("abs(`-1.50`)", "1.50")]
	[InlineData("abs(`-12345678901234567890`)", "12345678901234567890")]
	[InlineData("ceil(`1e-999999999`)", "1")]
	[InlineData("floor(`-1e-999999999`)", "-1")]
	[InlineData("ceil(`-0.5`)", "0")]
	[InlineData("floor(`12345678901234567890.5`)", "12345678901234567890")]
	[InlineData("ceil(`99.5`)", "100")]
	[InlineData("floor(`-199.5e0`)", "-200")]
	public void Rounding_ShouldBeExact(string expression, string expected)
	{
		Assert.Equal(expected, Run(expression));
	}

	[Theory]
	[InlineData("to_number('9007199254740993')", "9007199254740993")]
	[InlineData("to_number('01')", "1")]
	[InlineData("to_number('-0')", "0")]
	[InlineData("to_number('1.')", "1")]
	[InlineData("to_number('+.5e1')", "5")]
	[InlineData("to_number('12345678901234567890')", "1.2345678901234567E+19")]
	[InlineData("to_number('1_000')", "null")]
	[InlineData("to_number(' 1')", "null")]
	public void ToNumber_ShouldReadWhatThePreviousImplementationRead(string expression, string expected)
	{
		Assert.Equal(expected, Run(expression));
	}

	[Theory]
	[InlineData("find_first(s, 'a', z)")]
	[InlineData("find_last(s, 'a', `0`, z)")]
	[InlineData("replace(s, 'a', 'b', z)")]
	[InlineData("split(s, 'a', z)")]
	[InlineData("pad_left(s, `5`, z)")]
	[InlineData("trim(s, z)")]
	[InlineData("group_by(`[\"a\"]`, &@)")]
	[InlineData("group_by(`[[1]]`, &'k')")]
	[InlineData("sort_by(`[]`, `1`)")]
	[InlineData("map(&@, o)")]
	public void CommunityAndExpressionFunctions_WithAWrongType_ShouldBeRefused(string expression)
	{
		Assert.Equal(JmesPathErrorType.InvalidType, Refused(expression));
	}

	[Theory]
	[InlineData("split('abc', '', `9223372036854775807`)", """["a","b","c"]""")]
	[InlineData("split('a,b', ',', `1e300`)", """["a","b"]""")]
	[InlineData("replace('aaa', 'a', 'b', `1e300`)", "\"bbb\"")]
	[InlineData("pad_left('a', `-0`)", "\"a\"")]
	public void CommunityFunctions_ShouldTakeHugeCounts(string expression, string expected)
	{
		Assert.Equal(expected, Run(expression));
	}

	[Theory]
	[InlineData("round(s)")]
	[InlineData("round(`1`, z)")]
	[InlineData("pow(o, `1`)")]
	[InlineData("pow(`1`, z)")]
	[InlineData("sqrt(s)")]
	[InlineData("index_of(o, 'a')")]
	[InlineData("index_of(s, z)")]
	[InlineData("index_of(s, &s)")]
	[InlineData("unique(o)")]
	[InlineData("chunk(s, `1`)")]
	[InlineData("chunk(`[]`, s)")]
	[InlineData("range(`0`, z)")]
	[InlineData("pick(s, `[]`)")]
	[InlineData("pick(o, s)")]
	[InlineData("omit(o, `[1]`)")]
	[InlineData("flatten_deep(o)")]
	public void ExtensionFunctions_WithAWrongType_ShouldBeRefused(string expression)
	{
		Assert.Equal(JmesPathErrorType.InvalidType, Refused(expression));
	}

	[Theory]
	[InlineData("round()")]
	[InlineData("round(`1`, `1`, `1`)")]
	[InlineData("pow(`1`)")]
	[InlineData("sqrt()")]
	[InlineData("index_of(s)")]
	[InlineData("unique()")]
	[InlineData("chunk(`[]`)")]
	[InlineData("range(`1`)")]
	[InlineData("pick(o)")]
	[InlineData("omit(o)")]
	[InlineData("flatten_deep(`[]`, `[]`)")]
	public void ExtensionFunctions_WithAWrongNumberOfArguments_ShouldBeRefused(string expression)
	{
		Assert.Equal(JmesPathErrorType.InvalidArity, Refused(expression));
	}

	// Millions of digits, or an exponent far beyond them, are answered from the digit text.
	[Theory]
	[InlineData("round(`1e-999999999999999`, `28`)", "0")]
	[InlineData("round(`1000000000000000000000000000000e-30`)", "1")]
	[InlineData("round(`0e999999999999`)", "0")]
	public void Round_OfAnExtremeNumber_ShouldNotWriteItOut(string expression, string expected)
	{
		Assert.Equal(expected, Run(expression));
	}
}
