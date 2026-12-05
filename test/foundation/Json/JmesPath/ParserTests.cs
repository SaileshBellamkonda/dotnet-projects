// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.JmesPath.Internal;

namespace GoldBull.Json.JmesPath;

/// <summary>
/// Tests the trees, errors and limits of the parser on the grammar of the standard.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ParserTests
{
	private const int VERY_DEEP = 100_000;

	private static readonly JmesPathOptions Unbounded = new() { MaxExpressionLength = int.MaxValue };

	private static JmesPathException Refused(string expression, JmesPathOptions? options = null)
		=> Assert.Throws<JmesPathException>(() => TreeText.Parse(expression, options));

	private static void AssertTooDeep(string expression, JmesPathOptions? options = null)
		=> Assert.Equal(JmesPathErrorType.LimitExceeded, Refused(expression, options).ErrorType);

	private static string Repeat(string text, int count)
		=> string.Concat(Enumerable.Repeat(text, count));

	private static string Nest(string open, string inner, string close, int levels)
		=> Repeat(open, levels) + inner + Repeat(close, levels);

	#region Trees

	[Theory]
	[InlineData("a", "a")]
	[InlineData("\"a b\"", "a b")]
	[InlineData("@", "@")]
	[InlineData("a.b.c", "(. a b c)")]
	[InlineData("@.a", "(. @ a)")]
	[InlineData("a.\"b\".c", "(. a b c)")]
	[InlineData(" a . b [ 0 ] ", "(. a b [0])")]
	[InlineData("a[0].b", "(. a [0] b)")]
	[InlineData("a[-1]", "(. a [-1])")]
	[InlineData("a[007]", "(. a [7])")]
	[InlineData("[1]", "(. @ [1])")]
	[InlineData("`[1]`[0]", "(. `[1]` [0])")]
	[InlineData("'x'", "'x'")]
	[InlineData("(a.b).c", "(. (. a b) c)")]
	[InlineData("(a)", "a")]
	public void Parse_OfPathsAndIndexes_ShouldGiveOneSequence(string expression, string expected)
	{
		Assert.Equal(expected, TreeText.Of(expression));
	}

	[Theory]
	[InlineData("a[99999999999999999999]", "(. a [2147483647])")]
	[InlineData("a[-99999999999999999999]", "(. a [-2147483647])")]
	[InlineData("a[-2147483648]", "(. a [-2147483647])")]
	[InlineData("a[-2147483648:2147483648:-2147483648]", "(. a (slice -2147483647:2147483647:-2147483647 @))")]
	public void Parse_OfAHugeIndex_ShouldSaturate(string expression, string expected)
	{
		Assert.Equal(expected, TreeText.Of(expression));
	}

	[Theory]
	[InlineData("a[1:3]", "(. a (slice 1:3: @))")]
	[InlineData("a[:2]", "(. a (slice :2: @))")]
	[InlineData("a[3:]", "(. a (slice 3:: @))")]
	[InlineData("a[:]", "(. a (slice :: @))")]
	[InlineData("a[::-1]", "(. a (slice ::-1 @))")]
	[InlineData("a[1:2:3]", "(. a (slice 1:2:3 @))")]
	[InlineData("a[::0]", "(. a (slice ::0 @))")]
	[InlineData("[1:]", "(. @ (slice 1:: @))")]
	[InlineData("a[0:2][0]", "(. a (slice 0:2: (. @ [0])))")]
	public void Parse_OfASlice_ShouldGiveAProjection(string expression, string expected)
	{
		Assert.Equal(expected, TreeText.Of(expression));
	}

	[Theory]
	[InlineData("a[*]", "(. a (list @))")]
	[InlineData("a[ * ].b", "(. a (list (. @ b)))")]
	[InlineData("[*].a", "(. @ (list (. @ a)))")]
	[InlineData("a[*].b.c", "(. a (list (. @ b c)))")]
	[InlineData("a[*][0]", "(. a (list (. @ [0])))")]
	[InlineData("a[*].b[*].c", "(. a (list (. @ b (list (. @ c)))))")]
	[InlineData("a[*][*]", "(. a (list (. @ (list @))))")]
	[InlineData("a.*", "(. a (values @))")]
	[InlineData("a.*.b", "(. a (values (. @ b)))")]
	[InlineData("*", "(. @ (values @))")]
	[InlineData("*.a", "(. @ (values (. @ a)))")]
	[InlineData("a[?b]", "(. a (filter b @))")]
	[InlineData("a[?b].c", "(. a (filter b (. @ c)))")]
	[InlineData("[?a == `1`]", "(. @ (filter (a == `1`) @))")]
	[InlineData("a[?b | c]", "(. a (filter (b | c) @))")]
	[InlineData("a[]", "(. a (flatten @))")]
	[InlineData("[]", "(. @ (flatten @))")]
	[InlineData("a[*].b[]", "(. a (list (. @ b)) (flatten @))")]
	[InlineData("a[*].b[*].c[].d", "(. a (list (. @ b (list (. @ c)))) (flatten (. @ d)))")]
	[InlineData("a[][].b", "(. a (flatten @) (flatten (. @ b)))")]
	[InlineData("(a[*].b)[0]", "(. (. a (list (. @ b))) [0])")]
	[InlineData("a[*].[b]", "(. a (list (. @ [b])))")]
	public void Parse_OfAProjection_ShouldApplyTheRestToEachItemUntilItIsFlattened(string expression, string expected)
	{
		Assert.Equal(expected, TreeText.Of(expression));
	}

	[Theory]
	[InlineData("[a, b]", "[a, b]")]
	[InlineData("{x: a, \"y z\": b.c}", "{x: a, y z: (. b c)}")]
	[InlineData("{a: a}.a", "(. {a: a} a)")]
	[InlineData("a.[b]", "(. a [b])")]
	[InlineData("a.{x: b}", "(. a {x: b})")]
	[InlineData("[*.a]", "[(. @ (values (. @ a)))]")]
	[InlineData("a.[*]", "(. a [(. @ (values @))])")]
	[InlineData("[[0]]", "[(. @ [0])]")]
	[InlineData("[let, in]", "[let, in]")]
	public void Parse_OfAMultiSelect_ShouldKeepItsExpressions(string expression, string expected)
	{
		Assert.Equal(expected, TreeText.Of(expression));
	}

	[Theory]
	[InlineData("a | b | c", "(a | b | c)")]
	[InlineData("a[*].b | [0]", "((. a (list (. @ b))) | (. @ [0]))")]
	[InlineData("a || b && c", "(a || (b && c))")]
	[InlineData("a && b || c && d", "((a && b) || (c && d))")]
	[InlineData("(a || b) && c", "((a || b) && c)")]
	[InlineData("a == b && c != d", "((a == b) && (c != d))")]
	[InlineData("a < b == c > d <= e >= f", "(a < b == c > d <= e >= f)")]
	[InlineData("a[*].b == c", "((. a (list (. @ b))) == c)")]
	[InlineData("!a == b", "((! a) == b)")]
	[InlineData("!a.b", "(! (. a b))")]
	[InlineData("!a[0]", "(! (. a [0]))")]
	[InlineData("!a[?b]", "(! (. a (filter b @)))")]
	[InlineData("!!a", "(! (! a))")]
	[InlineData("!a | b", "((! a) | b)")]
	[InlineData("a && !b", "(a && (! b))")]
	public void Parse_OfLogicAndComparisons_ShouldBindByPrecedence(string expression, string expected)
	{
		Assert.Equal(expected, TreeText.Of(expression));
	}

	[Theory]
	[InlineData("length(@)", "length(@)")]
	[InlineData("abs (a)", "abs(a)")]
	[InlineData("a.length(@)", "(. a length(@))")]
	[InlineData("max_by(a, &b.c)", "max_by(a, &(. b c))")]
	[InlineData("map(&a | b, @)", "map(&(a | b), @)")]
	[InlineData("not_null(a, b, c)", "not_null(a, b, c)")]
	[InlineData("abs(&a)", "abs(&a)")]
	[InlineData("length(@)[0]", "(. length(@) [0])")]
	[InlineData("sort(a)[*].b", "(. sort(a) (list (. @ b)))")]
	public void Parse_OfAFunctionCall_ShouldKeepItsArguments(string expression, string expected)
	{
		Assert.Equal(expected, TreeText.Of(expression));
	}

	[Fact]
	public void Parse_ShouldTakeTheCustomFunctionsOfTheCaller()
	{
		Dictionary<string, FunctionSignature> functions = new(StringComparer.Ordinal) { ["mine"] = new("mine", 0, 1) };

		SyntaxNode node = ExpressionParser.Parse("mine()", new JmesPathOptions(), functions);

		Assert.Equal("mine", Assert.IsType<FunctionNode>(node).Function.Name);
		Assert.Equal(
			JmesPathErrorType.UnknownFunction,
			Assert.Throws<JmesPathException>(() => ExpressionParser.Parse("abs(a)", new JmesPathOptions(), functions)).ErrorType);
	}

	#endregion

	#region Literals

	[Theory]
	[InlineData("`1.50`", "`1.50`")]
	[InlineData("` 1e2 `", "`1e2`")]
	[InlineData("`{\"a\":1,\"a\":2}`", "`{\"a\":1,\"a\":2}`")]
	[InlineData("`\"a\\`b\"`", "`\"a`b\"`")]
	public void Parse_OfALiteral_ShouldKeepItsText(string expression, string expected)
	{
		Assert.Equal(expected, TreeText.Of(expression));
	}

	[Theory]
	[InlineData("`foo`")]
	[InlineData("``")]
	[InlineData("`{`")]
	[InlineData("`1 2`")]
	[InlineData("`'a'`")]
	[InlineData("`[1,]`")]
	[InlineData("`NaN`")]
	[InlineData("`// c\n1`")]
	[InlineData("`\"\\ud800\"`")]
	[InlineData("`{\"\\udc00\":1}`")]
	public void Parse_OfALiteralThatIsNoJson_ShouldBeASyntaxError(string expression)
	{
		JmesPathException error = Refused(expression);

		Assert.Equal(JmesPathErrorType.Syntax, error.ErrorType);
		Assert.Equal(0, error.Position);
	}

	[Fact]
	public void Parse_OfALiteralDeeperThanADocumentMayBe_ShouldBeRefused()
	{
		JmesPathOptions options = new() { MaxDocumentDepth = 3 };

		TreeText.Parse("`[[{\"a\":1}]]`", options);

		AssertTooDeep("`[[[[]]]]`", options);
		AssertTooDeep("`" + Nest("[", "1", "]", VERY_DEEP) + "`", Unbounded);
		AssertTooDeep("`" + Nest("{\"a\":", "1", "}", VERY_DEEP) + "`", Unbounded);
	}

	#endregion

	#region Errors

	[Theory]
	[InlineData("", 0)]
	[InlineData("   ", 3)]
	[InlineData("a#", 1)]
	[InlineData("a..b", 2)]
	[InlineData("a b", 2)]
	[InlineData("a.", 2)]
	[InlineData(".a", 0)]
	[InlineData("a.1", 2)]
	[InlineData("a.@", 2)]
	[InlineData("a.&b", 2)]
	[InlineData("a.(b)", 2)]
	[InlineData("a.[0]", 3)]
	[InlineData("a.[]", 2)]
	[InlineData("\"\"", 0)]
	[InlineData("a.\"\"", 2)]
	[InlineData("{\"\": a}", 1)]
	[InlineData("a.[?b]", 2)]
	[InlineData("a,b", 1)]
	[InlineData("a)", 1)]
	[InlineData("(a", 2)]
	[InlineData("()", 1)]
	[InlineData("@()", 1)]
	[InlineData("\"abs\"(a)", 5)]
	[InlineData("&a", 0)]
	[InlineData("[&a]", 1)]
	[InlineData("a & b", 2)]
	[InlineData("a=b", 1)]
	[InlineData("[num,]", 5)]
	[InlineData("[num str]", 5)]
	[InlineData("{}", 1)]
	[InlineData("{a}", 2)]
	[InlineData("{1: a}", 1)]
	[InlineData("{a: }", 4)]
	[InlineData("{a: b,}", 6)]
	[InlineData("arr[", 4)]
	[InlineData("arr[]]", 5)]
	[InlineData("arr[ ]", 5)]
	[InlineData("arr[a]", 4)]
	[InlineData("arr[-]", 4)]
	[InlineData("arr[- 1]", 4)]
	[InlineData("arr[0.5]", 5)]
	[InlineData("arr[1:a]", 6)]
	[InlineData("arr[1:2:3:4]", 9)]
	[InlineData("[1", 2)]
	[InlineData("a[?]", 3)]
	[InlineData("a[?b", 4)]
	[InlineData("a[**]", 2)]
	[InlineData("a[*](b)", 4)]
	[InlineData("| a", 0)]
	[InlineData("a |", 3)]
	[InlineData("a || ", 5)]
	[InlineData("a ==", 4)]
	[InlineData("!", 1)]
	[InlineData("length(@,)", 9)]
	[InlineData("length(,@)", 7)]
	[InlineData("length(@", 8)]
	public void Parse_WithASyntaxError_ShouldSayWhereItIs(string expression, int position)
	{
		JmesPathException error = Refused(expression);

		Assert.Equal(JmesPathErrorType.Syntax, error.ErrorType);
		Assert.Equal(position, error.Position);
	}

	[Theory]
	[InlineData("abs(a, a)", JmesPathErrorType.InvalidArity, 0)]
	[InlineData("f && abs()", JmesPathErrorType.InvalidArity, 5)]
	[InlineData("merge()", JmesPathErrorType.InvalidArity, 0)]
	[InlineData("zip()", JmesPathErrorType.InvalidArity, 0)]
	[InlineData("pad_left('a', `1`, '-', '-')", JmesPathErrorType.InvalidArity, 0)]
	[InlineData("no_such_function(a)", JmesPathErrorType.UnknownFunction, 0)]
	[InlineData("map(&Abs(@), a)", JmesPathErrorType.UnknownFunction, 5)]
	[InlineData("a (b)", JmesPathErrorType.UnknownFunction, 0)]
	[InlineData("in(a)", JmesPathErrorType.UnknownFunction, 0)]
	public void Parse_OfAWrongCall_ShouldBeRefused(string expression, JmesPathErrorType errorType, int position)
	{
		JmesPathException error = Refused(expression);

		Assert.Equal(errorType, error.ErrorType);
		Assert.Equal(position, error.Position);
	}

	#endregion

	#region Limits

	[Theory]
	[InlineData("!", "a", "")]
	[InlineData("(", "a", ")")]
	[InlineData("[", "a", "]")]
	[InlineData("{k:", "a", "}")]
	[InlineData("not_null(", "a", ")")]
	[InlineData("a[?", "a", "]")]
	[InlineData("map(&", "@", ", @)")]
	public void Parse_ShouldAcceptNestingUpToTheLimit_AndRefuseOneMore(string open, string inner, string close)
	{
		// The expression itself is the first level.
		TreeText.Parse(Nest(open, inner, close, 7), new() { MaxDepth = 8 });

		AssertTooDeep(Nest(open, inner, close, 8), new() { MaxDepth = 8 });
	}

	[Theory]
	[InlineData("a", "[*]")]
	[InlineData("a", ".*")]
	[InlineData("a", "[?a]")]
	[InlineData("a", "[0:1]")]
	public void Parse_OfProjectionsInsideProjections_ShouldCountTheirNesting(string first, string next)
	{
		TreeText.Parse(first + Repeat(next, 7), new() { MaxDepth = 8 });

		AssertTooDeep(first + Repeat(next, 8), new() { MaxDepth = 8 });
	}

	[Theory]
	[InlineData("a", "|@")]
	[InlineData("a", ".a")]
	[InlineData("a", "||a")]
	[InlineData("a", "&&a")]
	[InlineData("a", "==a")]
	[InlineData("a", "[0]")]
	[InlineData("a", "[]")]
	[InlineData("a", ".[a]")]
	public void Parse_OfALongFlatChain_ShouldNotCountItAsNesting(string first, string next)
	{
		TreeText.Parse(first + Repeat(next, 1_000), new() { MaxDepth = 8 });
	}

	[Theory]
	[InlineData("!", "a", "")]
	[InlineData("(", "a", ")")]
	[InlineData("[", "a", "]")]
	[InlineData("{k:", "a", "}")]
	[InlineData("not_null(", "a", ")")]
	[InlineData("a[?", "a", "]")]
	[InlineData("map(&", "@", ", @)")]
	[InlineData("a[*].[", "a", "]")]
	public void Parse_OfVeryDeepNesting_ShouldBeRefused(string open, string inner, string close)
	{
		AssertTooDeep(Nest(open, inner, close, VERY_DEEP), Unbounded);
	}

	[Fact]
	public void Parse_WithoutADepthLimit_ShouldStillNotOverflowTheStack()
	{
		AssertTooDeep(Nest("(", "a", ")", 1_000_000), Unbounded with { MaxDepth = int.MaxValue });
	}

	[Fact]
	public void Parse_OfAnOverlongExpression_ShouldBeRefused()
	{
		AssertTooDeep("abcd", new() { MaxExpressionLength = 3 });
	}

	#endregion
}
