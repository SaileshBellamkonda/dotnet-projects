// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Expressions.Testing;
using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions;

/// <summary>
/// The tree that the parser builds for the full profile.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DocumentParserTests
{
	/// <summary>Operators group by how tightly they bind.</summary>
	/// <param name="document">The document.</param>
	/// <param name="expected">The tree.</param>
	[Theory]
	[Trait("Case", "TC-EXPR-001")]
	[InlineData("v: (1 + 2 * 3)", "{v: (+ 1 (* 2 3))}")]
	[InlineData("v: (10 - 4 - 3)", "{v: (- (- 10 4) 3)}")]
	[InlineData("v: (true || false && false)", "{v: (|| true (&& false false))}")]
	[InlineData("v: (false ? 1 : true ? 2 : 3)", "{v: (? false 1 (? true 2 3))}")]
	[InlineData("v: (a ?? b ?? 4)", "{v: (?? (?? a b) 4)}")]
	[InlineData("v: (!a == -b < 1)", "{v: (== (! a) (< (- b) 1))}")]
	[InlineData("v: (-(a) * 2)", "{v: (* (- a) 2)}")]
	[InlineData("v: ((1 + 2) * 3)", "{v: (* (+ 1 2) 3)}")]
	public void Parse_ShouldGroupByPrecedence(string document, string expected)
	{
		// Act
		string tree = Parse(document);

		// Assert
		Assert.Equal(expected, tree);
	}

	/// <summary>Text and expressions alternate, and a dollar is text unless a brace follows.</summary>
	/// <param name="document">The document.</param>
	/// <param name="expected">The tree.</param>
	[Theory]
	[Trait("Case", "TC-EXPR-015")]
	[InlineData("v: t\"a${1 + 2}b\"", "{v: (t \"a\" (+ 1 2) \"b\")}")]
	[InlineData("v: t\"$${x}$\"", "{v: (t \"$\" x \"$\")}")]
	[InlineData("v: t\"\\$${x}\"", "{v: (t \"$\" x)}")]
	[InlineData("v: t\"${\"}\"}\"", "{v: (t \"}\")}")]
	[InlineData("v: t\"${{a: 1}}\"", "{v: (t {a: 1})}")]
	[InlineData("v: t\"plain\\n\"", "{v: \"plain\n\"}")]
	public void Parse_ShouldReadAnInterpolatedString(string document, string expected)
	{
		// Act
		string tree = Parse(document);

		// Assert
		Assert.Equal(expected, tree);
	}

	/// <summary>A comprehension has a variable, a list, a filter and a body.</summary>
	/// <param name="document">The document.</param>
	/// <param name="expected">The tree.</param>
	[Theory]
	[Trait("Case", "TC-EXPR-018")]
	[InlineData("v: ([for p in ports if p < 9000: {port: p}])", "{v: (for p ports (< p 9000) {port: p})}")]
	[InlineData("v: ([for x in []: x])", "{v: (for x [] - x)}")]
	[InlineData("v: ([x, 1])", "{v: [x, 1]}")]
	public void Parse_ShouldReadAComprehension(string document, string expected)
	{
		// Act
		string tree = Parse(document);

		// Assert
		Assert.Equal(expected, tree);
	}

	/// <summary>A reference is a name with steps, in place of a value or in an expression.</summary>
	/// <param name="document">The document.</param>
	/// <param name="expected">The tree.</param>
	[Theory]
	[Trait("Case", "TC-EVAL-003")]
	[InlineData("p: listen[\"port\"]\ni: $.l[1]", "{p: ([] listen \"port\"), i: ([] (. $ l) 1)}")]
	[InlineData("v: (a.b[c + 1].d)", "{v: (. ([] (. a b) (+ c 1)) d)}")]
	[InlineData("v: (host.env(\"X\") ?? len(a))", "{v: (?? (host.env \"X\") (len a))}")]
	[InlineData("other", "other")]
	public void Parse_ShouldReadReferencesAndSteps(string document, string expected)
	{
		// Act
		string tree = Parse(document);

		// Assert
		Assert.Equal(expected, tree);
	}

	/// <summary>Entries without keys are kept after the keys that precede them.</summary>
	/// <param name="document">The document.</param>
	/// <param name="expected">The tree.</param>
	[Theory]
	[Trait("Case", "TC-EVAL-001")]
	[InlineData("let a: 1\nb: 2\n...c\nimport \"x.lode\" as d\n/- let e: 1", "scope {b: 2}; 0: let a=1; 1: ...c; 1: import x.lode as d")]
	[InlineData("l: [1, ...x, ...(y + [2])]", "{l: [1, ...x, ...(+ y [2])]}")]
	[InlineData("type P: int & 1..65535 | len(<= 3)\nwhere (value > 0)\nwhere: 1", "scope {where: 1}; 0: type P (> value 0)")]
	public void Parse_ShouldKeepEntriesWithoutKeysInPlace(string document, string expected)
	{
		// Act
		string tree = Parse(document);

		// Assert
		Assert.Equal(expected, tree);
	}

	/// <summary>Each form of the type grammar is read.</summary>
	/// <param name="document">The document.</param>
	[Theory]
	[Trait("Case", "TC-EVAL-018")]
	[InlineData("type T: {a: string = \"x\"; b?: list<int>; \"c d\": map<string, @t(int) | null>\n e: =~\"^a\" & len(1..3) & != \"b\" & >= 1\n f: list<int>= []; g: any = (1 + 2) }")]
	[InlineData("type T: list<list<int>> |\n  float")]
	[InlineData("type T: @a.b")]
	[InlineData("type T: 2026-01-01..2026-12-31")]
	public void Parse_ShouldAcceptEveryTypeForm(string document)
	{
		// Act
		string tree = Parse(document);

		// Assert
		Assert.StartsWith("scope {}; 0: type T", tree, StringComparison.Ordinal);
	}

	/// <summary>A construct that does not end as it should is reported where it goes wrong.</summary>
	/// <param name="document">The document.</param>
	/// <param name="code">The expected code.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-EXPR-004")]
	[InlineData("v: (1 + )", "GBLD0201", 1, 9)]
	[InlineData("v: (1 2)", "GBLD0201", 1, 7)]
	[InlineData("v: (a ? 1)", "GBLD0201", 1, 10)]
	[InlineData("v: (a[1)", "GBLD0201", 1, 8)]
	[InlineData("v: (f(1;))", "GBLD0201", 1, 8)]
	[InlineData("v: ([for in x: 1])", "GBLD0201", 1, 13)]
	[InlineData("v: (", "GBLD0202", 1, 5)]
	[InlineData("v: t\"${1\"", "GBLD0102", 1, 9)]
	[InlineData("v: t\"a", "GBLD0102", 1, 4)]
	[InlineData("type T: {a int}", "GBLD0201", 1, 12)]
	[InlineData("type T: list<int", "GBLD0202", 1, 17)]
	[InlineData("import \"x\" as 1", "GBLD0201", 1, 15)]
	[InlineData("type x 1", "GBLD0201", 1, 8)]
	public void Parse_ShouldRefuseAMalformedConstruct(string document, string code, int line, int column)
	{
		// Act
		LodeReadResult result = Read(document, out _);

		// Assert
		LodeDiagnostic diagnostic = Assert.Single(result.Diagnostics);
		Assert.Equal((code, line, column), (diagnostic.Code, diagnostic.Line, diagnostic.Column));
	}

	/// <summary>Each nested construct adds a level.</summary>
	/// <param name="open">What opens a level.</param>
	/// <param name="close">What closes it.</param>
	[Theory]
	[Trait("Case", "TC-EXPR-004")]
	[InlineData("(", ")")]
	[InlineData("[", "]")]
	[InlineData("f(", ")")]
	[InlineData("a[", "]")]
	[InlineData("t\"${", "}\"")]
	[InlineData("[for x in ", ": 1]")]
	[InlineData("@T(", ")")]
	public void Parse_ShouldBoundNesting(string open, string close)
	{
		// Act
		LodeReadResult result = Read("v: (" + string.Concat(Enumerable.Repeat(open, 100000)), out _);
		LodeReadResult shallow = Read("v: (" + string.Concat(Enumerable.Repeat(open, 8)) + "1" + string.Concat(Enumerable.Repeat(close, 8)) + ")", out _);

		// Assert
		Assert.Equal("GBLD0011", Assert.Single(result.Diagnostics).Code);
		Assert.Empty(shallow.Diagnostics);
	}

	/// <summary>A standard tag may compute its string; a literal string is the tag itself.</summary>
	/// <param name="document">The document.</param>
	/// <param name="expected">The tree.</param>
	[Theory]
	[Trait("Case", "TC-EXPR-004")]
	[InlineData("v: @uuid(host.env(\"ID\"))", "{v: @uuid((host.env \"ID\"))}")]
	[InlineData("v: @decimal(\"1\" + x)", "{v: @decimal((+ \"1\" x))}")]
	[InlineData("v: @decimal(\"1.5\")", "{v: n:1.5}")]
	public void Parse_ShouldReadAComputedStandardTag(string document, string expected)
	{
		// Act
		string tree = Parse(document);

		// Assert
		Assert.Equal(expected, tree);
	}

	/// <summary>A word that only starts like a reserved word is a name.</summary>
	/// <param name="document">The document.</param>
	/// <param name="expected">The tree.</param>
	[Theory]
	[Trait("Case", "TC-EVAL-003")]
	[InlineData("a: nullable", "{a: nullable}")]
	[InlineData("a: (trueish - false-1)", "{a: (- trueish false-1)}")]
	[InlineData("a: [...nullable]", "{a: [...nullable]}")]
	public void Parse_ShouldReadANameThatStartsLikeAReservedWord(string document, string expected)
	{
		// Act
		string tree = Parse(document);

		// Assert
		Assert.Equal(expected, tree);
	}

	/// <summary>A list in an expression cannot begin with the name for: it starts a comprehension.</summary>
	/// <param name="document">The document.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-EXPR-018")]
	[InlineData("v: ([for])", 9)]
	[InlineData("v: ([for, 1])", 9)]
	[InlineData("v: ([for.in])", 9)]
	[InlineData("v: ([for x, 1])", 11)]
	public void Parse_ShouldRefuseAListThatBeginsWithTheNameFor(string document, int column)
	{
		// Act
		LodeReadResult result = Read(document, out _);

		// Assert
		LodeDiagnostic diagnostic = Assert.Single(result.Diagnostics);
		Assert.Equal(("GBLD0201", 1, column), (diagnostic.Code, diagnostic.Line, diagnostic.Column));
	}

	/// <summary>Each term of a type counts as one evaluation.</summary>
	/// <param name="terms">The number of terms.</param>
	/// <param name="depth">The limit, or 0 for the default.</param>
	/// <param name="code">The expected code, or null for none.</param>
	[Theory]
	[Trait("Case", "TC-ELIMIT-001")]
	[InlineData(8, 8, null)]
	[InlineData(9, 8, "GBLD0028")]
	[InlineData(512, 0, null)]
	[InlineData(1000, 0, "GBLD0028")]
	public void Parse_ShouldBoundTheDepthOfAUnion(int terms, int depth, string? code)
		=> AssertDepth("type T: " + string.Join(" | ", Enumerable.Range(1, terms)), depth, code);

	/// <summary>A term holds what is nested in it.</summary>
	/// <param name="document">The document.</param>
	/// <param name="code">The expected code, or null for none.</param>
	[Theory]
	[Trait("Case", "TC-ELIMIT-001")]
	[InlineData("type T: list<list<int>>", null)]
	[InlineData("type T: list<list<list<int>>>", "GBLD0028")]
	[InlineData("type T: {a: map<string, int | bool>}", "GBLD0028")]
	[InlineData("type T: @t(int | bool) | int", "GBLD0028")]
	public void Parse_ShouldCountTheTermsInsideATerm(string document, string? code)
		=> AssertDepth(document, 3, code);

	private static void AssertDepth(string document, int depth, string? code)
	{
		LodeLimits limits = depth == 0 ? new LodeLimits() : new LodeLimits { MaxEvaluationDepth = depth };
		Utf8LodeReader reader = new(Encoding.UTF8.GetBytes(document), new LodeReaderOptions { Profile = LodeProfile.Full, Limits = limits })
		{
			Syntax = new DocumentParser(),
		};
		Assert.Equal(code, reader.ReadDocument().Diagnostics.SingleOrDefault().Code);
	}

	/// <summary>Every vector of the corpus that evaluates parses without a diagnostic.</summary>
	[Fact]
	[Trait("Case", "TC-EVAL-001")]
	public void Parse_ShouldReadEveryFullProfileVectorThatSucceeds()
	{
		// Act
		(int count, List<string> failures) = ReadSucceedingVectors();

		// Assert
		Assert.NotEqual(0, count);
		Assert.Empty(failures);
	}

	private static (int Count, List<string> Failures) ReadSucceedingVectors()
	{
		int count = 0;
		List<string> failures = [];
		string folder = Path.Combine(AppContext.BaseDirectory, "corpus");
		foreach (string expected in Directory.EnumerateFiles(folder, "*.expected.lode"))
		{
			string input = expected.Replace(".expected.lode", ".input.lode", StringComparison.Ordinal);
			if (!File.Exists(input))
			{
				continue;
			}

			string text = File.ReadAllText(input);
			if (!text.Contains("%profile full", StringComparison.Ordinal))
			{
				continue;
			}

			count++;
			LodeReadResult result = Read(text, out _);
			failures.AddRange(result.Diagnostics.Select(diagnostic => $"{Path.GetFileName(input)} {diagnostic.Code} {diagnostic.Line}:{diagnostic.Column}"));
		}

		return (count, failures);
	}

	private static LodeReadResult Read(string text, out DocumentParser syntax)
	{
		syntax = new DocumentParser();
		Utf8LodeReader reader = new(Encoding.UTF8.GetBytes(text), new LodeReaderOptions { Profile = LodeProfile.Full }) { Syntax = syntax };
		return reader.ReadDocument();
	}

	private static string Parse(string text)
	{
		LodeReadResult result = Read(text, out _);
		Assert.Empty(result.Diagnostics);
		return TreeNotation.Of(Assert.IsType<LodeNode>(result.Document, exactMatch: false));
	}
}
