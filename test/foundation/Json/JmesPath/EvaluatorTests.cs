// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Json.JmesPath;

/// <summary>
/// Tests how projections, sequences and slices treat <c>null</c> and strings, and that evaluation stays within its limits.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EvaluatorTests
{
	private const string WITH_NULLS = """{"n":[1,null,2],"p":[{"a":1},{},null],"s":"abcde","a":[1,2,3]}""";

	private static string Run(string expression, string document = WITH_NULLS)
		=> JmesPathExpression.Parse(expression).EvaluateJson(document);

	private static JmesPathErrorType Refused(string expression, string document = WITH_NULLS)
		=> Assert.Throws<JmesPathException>(() => Run(expression, document)).ErrorType;

	private static string Doubled(int times)
		=> string.Join(" | ", Enumerable.Repeat("[@, @]", times));

	[Theory]
	[InlineData("n[*].type(@)", """["number","null","number"]""")]
	[InlineData("n[].type(@)", """["number","null","number"]""")]
	[InlineData("n[0:3].type(@)", """["number","null","number"]""")]
	[InlineData("n[*]", "[1,2]")]
	[InlineData("n[*].[@]", "[[1],[2]]")]
	[InlineData("n[*].{k: @}", """[{"k":1},{"k":2}]""")]
	[InlineData("p[*].a.type(@)", """["number"]""")]
	[InlineData("p[*].type(a)", """["number","null","null"]""")]
	public void Projection_ShouldApplyItsRightSideToEveryElement_AndDropNullResults(string expression, string expected)
	{
		Assert.Equal(expected, Run(expression));
	}

	[Theory]
	[InlineData("zz.type(@)", "null")]
	[InlineData("zz.length(@)", "null")]
	[InlineData("@.zz.type(@)", "null")]
	[InlineData("zz.a.b", "null")]
	[InlineData("type(zz)", "\"null\"")]
	[InlineData("zz | type(@)", "\"null\"")]
	public void SubExpression_WithANullLeftSide_ShouldGiveNull(string expression, string expected)
	{
		Assert.Equal(expected, Run(expression));
	}

	[Theory]
	[InlineData("s[0:2].length(@)", "2")]
	[InlineData("s[0:2][0]", "null")]
	[InlineData("a[-99999999999999999999:]", "[1,2,3]")]
	[InlineData("a[99999999999999999999:]", "[]")]
	[InlineData("a[::99999999999999999999]", "[1]")]
	[InlineData("a[::-99999999999999999999]", "[3]")]
	[InlineData("s[::-99999999999999999999]", "\"e\"")]
	public void Slice_ShouldTakeHugeBounds_AndGiveAStringForAString(string expression, string expected)
	{
		Assert.Equal(expected, Run(expression));
	}

	[Theory]
	[InlineData("a[::0]")]
	[InlineData("n[0][::0]")]
	public void Slice_WithAStepOfZero_ShouldBeRefusedWhateverItSlices(string expression)
	{
		Assert.Equal(JmesPathErrorType.InvalidValue, Refused(expression));
	}

	[Theory]
	[InlineData("max(`[1, 1.0]`)", "1.0")]
	[InlineData("max(`[1.0, 1]`)", "1")]
	[InlineData("min(`[1, 1.0]`)", "1.0")]
	[InlineData("min(`[1.0, 1]`)", "1")]
	[InlineData("sort(`[1.0, 1]`)", "[1.0,1]")]
	public void Ordering_OfEqualNumbers_ShouldTakeTheLast_AndKeepTheirTexts(string expression, string expected)
	{
		Assert.Equal(expected, Run(expression));
	}

	[Theory]
	[InlineData(" | @ == @")]
	[InlineData(" | to_string(@)")]
	public void Work_OnAValueThatSharesItsParts_ShouldBeCounted(string tail)
	{
		Assert.Equal(JmesPathErrorType.LimitExceeded, Refused(Doubled(40) + tail, "1"));
	}

	[Theory]
	[InlineData("[@]")]
	[InlineData("{a: @}")]
	public void Result_NestedDeeperThanTheLimits_ShouldBeRefused(string step)
	{
		string expression = string.Join(" | ", Enumerable.Repeat(step, 200));

		Assert.Equal(JmesPathErrorType.LimitExceeded, Refused(expression, "1"));
	}

	[Theory]
	[InlineData("a", """{"a":"\ud800"}""")]
	[InlineData("a == 'x'", """{"a":"\ud800"}""")]
	[InlineData("keys(@)", """{"\ud800":1}""")]
	public void Document_WithAnUnpairedSurrogate_ShouldBeRefusedWithAnErrorOfTheEngine(string expression, string document)
	{
		Assert.Equal(JmesPathErrorType.InvalidValue, Refused(expression, document));
	}

	[Fact]
	public void Node_ThatHoldsNoJsonValue_ShouldBeRefused()
	{
		JsonArray document = [JsonValue.Create(double.NaN)];

		JmesPathException error = Assert.Throws<JmesPathException>(() => JmesPathExpression.Parse("@").Evaluate(document));

		Assert.Equal(JmesPathErrorType.InvalidValue, error.ErrorType);
	}

	[Fact]
	public void Result_AsANode_ShouldKeepTheTextOfANumber()
	{
		using JsonDocument document = JsonDocument.Parse("""{"v":1.10}""");

		Assert.Equal("1.10", JmesPathExpression.Parse("v").Evaluate(document.RootElement)!.ToJsonString());
	}

	[Theory]
	[InlineData(0, 64, 64, 1, 1)]
	[InlineData(8, 0, 64, 1, 1)]
	[InlineData(8, 64, 0, 1, 1)]
	[InlineData(8, 64, 64, 0, 1)]
	[InlineData(8, 64, 64, 1, 0)]
	public void Engine_WithALimitBelowOne_ShouldThrow(int length, int depth, int documentDepth, int work, int cached)
	{
		JmesPathOptions options = new() { MaxExpressionLength = length, MaxDepth = depth, MaxDocumentDepth = documentDepth, MaxWork = work, MaxCachedExpressions = cached };

		Assert.Throws<ArgumentOutOfRangeException>(() => new JmesPathEngine(options: options));
	}
}
