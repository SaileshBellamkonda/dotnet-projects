// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.JmesPath;

/// <summary>
/// Tests the trees and errors of the parser on the community extensions: arithmetic, the root, <c>let</c> and variables.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ParserExtensionTests
{
	[Theory]
	[InlineData("a + b * c", "(a + (b * c))")]
	[InlineData("a * b + c", "((a * b) + c)")]
	[InlineData("(a + b) * c", "((a + b) * c)")]
	[InlineData("a - b - c", "(a - b - c)")]
	[InlineData("a * b % c // d / e", "(a * b % c // d / e)")]
	[InlineData("a - b % c", "(a - (b % c))")]
	[InlineData("a + b == c - d", "((a + b) == (c - d))")]
	[InlineData("a - b > a % b", "((a - b) > (a % b))")]
	[InlineData("a || b + c", "(a || (b + c))")]
	[InlineData("a - a || b", "((a - a) || b)")]
	[InlineData("a + b | @ * c", "((a + b) | (@ * c))")]
	[InlineData("a \u2212 b \u00D7 c \u00F7 d", "(a - (b * c / d))")]
	public void Parse_OfArithmetic_ShouldBindByPrecedence(string expression, string expected)
	{
		Assert.Equal(expected, TreeText.Of(expression));
	}

	[Theory]
	[InlineData("-a", "(neg a)")]
	[InlineData("+a", "(pos a)")]
	[InlineData("\u2212a", "(neg a)")]
	[InlineData("- -a", "(neg (neg a))")]
	[InlineData("-a + b", "((neg a) + b)")]
	[InlineData("a * -b", "(a * (neg b))")]
	[InlineData("a--b", "(a - (neg b))")]
	[InlineData("a - -b", "(a - (neg b))")]
	[InlineData("a + - + b", "(a + (neg (pos b)))")]
	[InlineData("-(a - b)", "(neg (a - b))")]
	[InlineData("-a[0]", "(neg (. a [0]))")]
	[InlineData("-a.b", "(neg (. a b))")]
	[InlineData("-a[*].b", "(neg (. a (list (. @ b))))")]
	[InlineData("-abs(c)", "(neg abs(c))")]
	[InlineData("!f + a", "((! f) + a)")]
	[InlineData("!(f + a)", "(! (f + a))")]
	[InlineData("!-a", "(! (neg a))")]
	public void Parse_OfASign_ShouldTakeTheWholePathAsItsOperand(string expression, string expected)
	{
		Assert.Equal(expected, TreeText.Of(expression));
	}

	[Theory]
	[InlineData("p[*].v + `1`", "((. p (list (. @ v))) + `1`)")]
	[InlineData("a[*] * b", "((. a (list @)) * b)")]
	[InlineData("a * arr[1]", "(a * (. arr [1]))")]
	[InlineData("a * o.list[0].v", "(a * (. o list [0] v))")]
	[InlineData("a * @.b", "(a * (. @ b))")]
	[InlineData("a.* * b", "((. a (values @)) * b)")]
	[InlineData("* * `2`", "((. @ (values @)) * `2`)")]
	[InlineData("a * *", "(a * (. @ (values @)))")]
	[InlineData("a[?b * c > d]", "(. a (filter ((b * c) > d) @))")]
	public void Parse_OfAStar_ShouldMultiplyOnlyAfterACompleteOperand(string expression, string expected)
	{
		Assert.Equal(expected, TreeText.Of(expression));
	}

	[Theory]
	[InlineData("$", "$")]
	[InlineData("$.k", "(. $ k)")]
	[InlineData("$[1]", "(. $ [1])")]
	[InlineData("a | $.k", "(a | (. $ k))")]
	[InlineData("a[?id == $.k]", "(. a (filter (id == (. $ k)) @))")]
	[InlineData("a.abs($.k)", "(. a abs((. $ k)))")]
	[InlineData("-$.k", "(neg (. $ k))")]
	[InlineData("'abc'[0:2]", "(. 'abc' (slice 0:2: @))")]
	[InlineData("$nope", "$nope")]
	public void Parse_OfTheRootAndOfVariables_ShouldReadThem(string expression, string expected)
	{
		Assert.Equal(expected, TreeText.Of(expression));
	}

	[Theory]
	[InlineData("let $x = k in $x", "(let $x=k in $x)")]
	[InlineData("let$x=k in$x", "(let $x=k in $x)")]
	[InlineData("let $x = k, $y = a.b in [$x, $y]", "(let $x=k, $y=(. a b) in [$x, $y])")]
	[InlineData("let $x = a | b in $x", "(let $x=(a | b) in $x)")]
	[InlineData("let $x = k in $x | y", "(let $x=k in ($x | y))")]
	[InlineData("let $x = k in $x + a", "(let $x=k in ($x + a))")]
	[InlineData("a + let $x = k in $x + b", "(a + (let $x=k in ($x + b)))")]
	[InlineData("(let $x = k in $x) + a", "((let $x=k in $x) + a)")]
	[InlineData("!let $x = k in $x", "(! (let $x=k in $x))")]
	[InlineData("a | let $x = k in $x", "(a | (let $x=k in $x))")]
	[InlineData("[let $x = k in $x, k]", "[(let $x=k in $x), k]")]
	[InlineData("{r: let $x = k in $x}", "{r: (let $x=k in $x)}")]
	[InlineData("a[?let $x = id in $x > `1`]", "(. a (filter (let $x=id in ($x > `1`)) @))")]
	[InlineData("map(&let $y = @ in $y, @)", "map(&(let $y=@ in $y), @)")]
	[InlineData("let $x = let $y = k in $y in $x", "(let $x=(let $y=k in $y) in $x)")]
	[InlineData("let $let = a in $let", "(let $let=a in $let)")]
	[InlineData("let $in = in in $in", "(let $in=in in $in)")]
	[InlineData("let", "let")]
	[InlineData("in", "in")]
	[InlineData("let.a", "(. let a)")]
	[InlineData("let || in", "(let || in)")]
	public void Parse_OfLet_ShouldEndItsBodyAsLateAsPossible(string expression, string expected)
	{
		Assert.Equal(expected, TreeText.Of(expression));
	}

	[Theory]
	[InlineData("a ** b", 5)]
	[InlineData("a + 1", 4)]
	[InlineData("a-1", 1)]
	[InlineData("a +", 3)]
	[InlineData("a *", 3)]
	[InlineData("+", 1)]
	[InlineData("a / / b", 4)]
	[InlineData("a \u2013 b", 2)]
	[InlineData("let $1 = k in $1", 4)]
	[InlineData("let $x-y = k in k", 6)]
	[InlineData("let $ = k in k", 4)]
	[InlineData("let $x = k, in $x", 12)]
	[InlineData("let in k", 4)]
	[InlineData("let $x k in $x", 7)]
	[InlineData("let $x = k $x", 11)]
	[InlineData("let $x = k of $x", 11)]
	[InlineData("let x = k in x", 4)]
	[InlineData("let $x = k in", 13)]
	[InlineData("let $x = in k", 12)]
	[InlineData("a.let $x = k in $x", 6)]
	[InlineData("a.$", 2)]
	[InlineData("@.$", 2)]
	[InlineData("a.$x", 2)]
	[InlineData("$$", 1)]
	[InlineData("$.", 2)]
	[InlineData("$a $b", 3)]
	[InlineData("a ? b : c", 2)]
	public void Parse_WithASyntaxErrorInAnExtension_ShouldSayWhereItIs(string expression, int position)
	{
		JmesPathException error = Assert.Throws<JmesPathException>(() => TreeText.Parse(expression));

		Assert.Equal(JmesPathErrorType.Syntax, error.ErrorType);
		Assert.Equal(position, error.Position);
	}

	[Theory]
	[InlineData("let $v = a in ", "$v")]
	[InlineData("-", "a")]
	[InlineData("+", "a")]
	public void Parse_OfVeryDeepNesting_ShouldBeRefused(string open, string inner)
	{
		string expression = string.Concat(Enumerable.Repeat(open, 100_000)) + inner;

		JmesPathException error = Assert.Throws<JmesPathException>(
			() => TreeText.Parse(expression, new() { MaxExpressionLength = int.MaxValue }));

		Assert.Equal(JmesPathErrorType.LimitExceeded, error.ErrorType);
	}

	[Theory]
	[InlineData("+a")]
	[InlineData("-a")]
	[InlineData("*a")]
	[InlineData("//a")]
	[InlineData("%a")]
	public void Parse_OfALongFlatArithmeticChain_ShouldNotCountItAsNesting(string next)
	{
		TreeText.Parse("a" + string.Concat(Enumerable.Repeat(next, 1_000)), new() { MaxDepth = 8 });
	}
}
