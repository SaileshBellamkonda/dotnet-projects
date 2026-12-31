// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Expressions.Testing;
using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions;

/// <summary>
/// Names, references, let, spread and order.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class EvaluationTests
{
	/// <summary>The result holds no let entry and reads as data.</summary>
	/// <param name="document">The document.</param>
	/// <param name="expected">The data.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EVAL-001")]
	[Trait("Category", "Pending")]
	[InlineData("%profile full\n\nlet base-port: 8000\nreplicas: 3\nlisten {\n  host: \"0.0.0.0\"\n  port: (base-port + replicas)\n}\nurl: t\"http://${listen.host}:${listen.port}/\"", "replicas: 3\nlisten: { host: \"0.0.0.0\"; port: 8003 }\nurl: \"http://0.0.0.0:8003/\"")]
	public Task Evaluate_ShouldLeaveOnlyData(string document, string expected)
		=> Evaluation.AssertDataAsync(document, expected);

	/// <summary>The innermost declaration wins, and $ is the root.</summary>
	/// <param name="document">The document.</param>
	/// <param name="expected">The data.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EVAL-002")]
	[Trait("Category", "Pending")]
	[InlineData("x: 1\na { x: 2; y: (x) }\nb { y: (x) }\nc { x: 3; y: ($.x) }", "x: 1\na { x: 2; y: 2 }\nb { y: 1 }\nc { x: 3; y: 1 }")]
	public Task Evaluate_ShouldLookNamesUpFromTheInsideOut(string document, string expected)
		=> Evaluation.AssertDataAsync(document, expected);

	/// <summary>A reference stands in place of a value.</summary>
	/// <param name="document">The document.</param>
	/// <param name="expected">The data.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EVAL-003")]
	[Trait("Category", "Pending")]
	[InlineData("listen { port: 80 }\nport: $.listen.port\np: listen[\"port\"]\nl: [1, 2]\ni: l[1]", "listen { port: 80 }\nport: 80\np: 80\nl: [1, 2]\ni: 2")]
	public Task Evaluate_ShouldFollowReferencesWithoutParentheses(string document, string expected)
		=> Evaluation.AssertDataAsync(document, expected);

	/// <summary>A reference reaches a later entry.</summary>
	/// <param name="document">The document.</param>
	/// <param name="expected">The data.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EVAL-004")]
	[Trait("Category", "Pending")]
	[InlineData("a: (b + 1)\nb: 2", "a: 3\nb: 2")]
	[InlineData("b: 2\na: (b + 1)", "b: 2\na: 3")]
	public Task Evaluate_ShouldNotDependOnTheOrderOfEntries(string document, string expected)
		=> Evaluation.AssertDataAsync(document, expected);

	/// <summary>An unknown name is reported also in a skipped branch.</summary>
	/// <param name="document">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EVAL-005")]
	[Trait("Category", "Pending")]
	[InlineData("a: (nosuch)", 1, 5)]
	[InlineData("a: (false ? nosuch : 1)", 1, 13)]
	public Task Evaluate_ShouldReportAnUnknownName(string document, int line, int column)
		=> Evaluation.AssertErrorAsync(document, "GBLD0401", line, column);

	/// <summary>A step that finds nothing is an error at the access.</summary>
	/// <param name="expression">The expression.</param>
	/// <param name="column">The column of the access.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EVAL-006")]
	[Trait("Category", "Pending")]
	[InlineData("m.x", 6)]
	[InlineData("l[1]", 6)]
	[InlineData("l[-1]", 6)]
	[InlineData("l[\"a\"]", 6)]
	[InlineData("m[0]", 6)]
	[InlineData("$.l.x", 8)]
	public Task Evaluate_ShouldReportAMissingMember(string expression, int column)
		=> Evaluation.AssertErrorAsync("m: {}\nl: [1]\nv: (" + expression + ")", "GBLD0408", 3, column);

	/// <summary>A quoted index reads any key.</summary>
	/// <param name="document">The document.</param>
	/// <param name="expected">The data.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EVAL-007")]
	[Trait("Category", "Pending")]
	[InlineData("\"content type\": \"t\"\nv: ($[\"content type\"])", "\"content type\": \"t\"\nv: \"t\"")]
	public Task Evaluate_ShouldReadAKeyThatIsNoIdentifier(string document, string expected)
		=> Evaluation.AssertDataAsync(document, expected);

	/// <summary>A value that depends on itself is reported at the reference that closes the cycle.</summary>
	/// <param name="document">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EVAL-008")]
	[Trait("Category", "Pending")]
	[InlineData("let a: (b + 1)\nlet b: (a + 1)", 2, 9)]
	[InlineData("port: (port + 1)", 1, 8)]
	[InlineData("m { x: m }", 1, 8)]
	public Task Evaluate_ShouldReportACycle(string document, int line, int column)
		=> Evaluation.AssertErrorAsync(document, "GBLD0402", line, column);

	/// <summary>A skipped branch forms no cycle.</summary>
	/// <param name="document">The document.</param>
	/// <param name="expected">The data.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EVAL-009")]
	[Trait("Category", "Pending")]
	[InlineData("a: (true ? 1 : a)", "a: 1")]
	public Task Evaluate_ShouldNotFollowASkippedBranch(string document, string expected)
		=> Evaluation.AssertDataAsync(document, expected);

	/// <summary>A let name is used and left out.</summary>
	/// <param name="document">The document.</param>
	/// <param name="expected">The data.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EVAL-010")]
	[Trait("Category", "Pending")]
	[InlineData("let n: 2\na { v: (n) }", "a { v: 2 }")]
	public Task Evaluate_ShouldBindALetName(string document, string expected)
		=> Evaluation.AssertDataAsync(document, expected);

	/// <summary>A step sees the data of a map only.</summary>
	/// <param name="document">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EVAL-010")]
	[Trait("Category", "Pending")]
	[InlineData("let n: 2\nv: ($.n)", 2, 6)]
	public Task Evaluate_ShouldNotFindALetNameThroughAPath(string document, int line, int column)
		=> Evaluation.AssertErrorAsync(document, "GBLD0408", line, column);

	/// <summary>Every entry is evaluated.</summary>
	/// <param name="document">The document.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EVAL-011")]
	[Trait("Category", "Pending")]
	[InlineData("let x: (1 / 0)\na: 1")]
	public Task Evaluate_ShouldEvaluateAnUnusedLet(string document)
		=> Evaluation.AssertCodeAsync(document, "GBLD0407");

	/// <summary>Only the first error is reported.</summary>
	/// <param name="document">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EVAL-012")]
	[Trait("Category", "Pending")]
	[InlineData("a: (1 / 0)\nb: (1 + \"x\")", 1, 7)]
	public Task Evaluate_ShouldStopAtTheFirstErrorInDocumentOrder(string document, int line, int column)
		=> Evaluation.AssertErrorAsync(document, "GBLD0407", line, column);

	/// <summary>A name is declared once in a map.</summary>
	/// <param name="document">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EVAL-013")]
	[InlineData("let a: 1\nlet a: 2", 2, 5)]
	[InlineData("let a: 1\na: 2", 2, 1)]
	[InlineData("type T: int\ntype T: int", 2, 6)]
	[InlineData("type int: string", 1, 6)]
	[InlineData("type R: {a: int; a: int}", 1, 18)]
	[InlineData("import \"x\" as a\na: 1", 2, 1)]
	public Task Evaluate_ShouldReportANameDeclaredTwice(string document, int line, int column)
		=> Evaluation.AssertErrorAsync(document, "GBLD0414", line, column);

	/// <summary>A spread adds entries and elements where it stands.</summary>
	/// <param name="document">The document.</param>
	/// <param name="expected">The data.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EVAL-014")]
	[Trait("Category", "Pending")]
	[InlineData("%profile full\n\nlet common: { retries: 3 }\nlet extra: [\"eu\"]\nservice { ...common; name: \"orders\" }\ntags: [\"prod\", ...extra]", "service { retries: 3; name: \"orders\" }\ntags: [\"prod\", \"eu\"]")]
	public Task Evaluate_ShouldSpreadMapsAndLists(string document, string expected)
		=> Evaluation.AssertDataAsync(document, expected);

	/// <summary>A spread of another kind is reported at its dots.</summary>
	/// <param name="document">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EVAL-015")]
	[InlineData("a: [...1]", 1, 5)]
	[InlineData("...[1]", 1, 1)]
	[InlineData("b: [...{}]", 1, 5)]
	public Task Evaluate_ShouldRefuseASpreadOfAnotherKind(string document, int line, int column)
		=> Evaluation.AssertErrorAsync(document, "GBLD0409", line, column);

	/// <summary>A spread and the map give one key twice.</summary>
	/// <param name="document">The document.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EVAL-016")]
	[Trait("Category", "Pending")]
	[InlineData("let c: {x: 1}\nm { ...c; x: 2 }")]
	public Task Evaluate_ShouldReportAKeyThatASpreadGivesTwice(string document)
		=> Evaluation.AssertCodeAsync(document, "GBLD0302");

	/// <summary>Only written keys are found by name.</summary>
	/// <param name="document">The document.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EVAL-017")]
	[Trait("Category", "Pending")]
	[InlineData("let c: {x: 1}\nm { ...c; y: (x) }")]
	public Task Evaluate_ShouldNotFindASpreadKeyByName(string document)
		=> Evaluation.AssertCodeAsync(document, "GBLD0401");

	/// <summary>A type declaration validates nothing and is left out.</summary>
	/// <param name="document">The document.</param>
	/// <param name="expected">The data.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EVAL-018")]
	[Trait("Category", "Pending")]
	[InlineData("type P: int\nwhere (value > 0)\nport: -1", "port: -1")]
	public Task Evaluate_ShouldLeaveTypeDeclarationsOut(string document, string expected)
		=> Evaluation.AssertDataAsync(document, expected);

	/// <summary>Words that start keyword forms stay keys.</summary>
	/// <param name="document">The document.</param>
	/// <param name="expected">The data.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EVAL-019")]
	[InlineData("let: 1\ntype: 2\nimport: 3\nwhere: 4", "let: 1\ntype: 2\nimport: 3\nwhere: 4")]
	[InlineData("import \"x\" { a: 1 }\ntype \"y\" { z: 2 }", "import: { x: { a: 1 } }\ntype: { y: { z: 2 } }")]
	[InlineData("a: @T(-1)\nb: @C({c: [1, 2]})\nd.e: \"${f}\"", "a: @T(-1)\nb: @C({c: [1, 2]})\nd.e: \"${f}\"")]
	public Task Evaluate_ShouldKeepADataDocumentAsItIs(string document, string expected)
		=> Evaluation.AssertDataAsync(document, expected);

	/// <summary>Every valid data vector of the corpus evaluates to the data that the data profile reads.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-EVAL-019")]
	public async Task Evaluate_ShouldKeepEveryValidCorpusDocument()
	{
		// Arrange
		List<(string Name, byte[] Utf8, LodeNode Data)> documents = ValidDocuments();

		// Act
		List<string> different = await DifferencesAsync(documents);

		// Assert
		Assert.NotEmpty(documents);
		Assert.Empty(different);
	}

	private static List<(string Name, byte[] Utf8, LodeNode Data)> ValidDocuments()
	{
		List<(string Name, byte[] Utf8, LodeNode Data)> documents = [];
		foreach (string file in Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "corpus"), "*.input.lode"))
		{
			byte[] utf8 = File.ReadAllBytes(file);
			Utf8LodeReader reader = new(utf8);
			if (reader.ReadDocument().Document is { } data)
			{
				documents.Add((Path.GetFileName(file), utf8, data));
			}
		}

		return documents;
	}

	private static async Task<List<string>> DifferencesAsync(List<(string Name, byte[] Utf8, LodeNode Data)> documents)
	{
		List<string> different = [];
		foreach ((string name, byte[] utf8, LodeNode data) in documents)
		{
			LodeReadResult result = await LodeEvaluator.EvaluateAsync(utf8, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);
			if (!data.Equals(result.Document))
			{
				different.Add(name);
			}
		}

		return different;
	}

	/// <summary>A data directive narrows the reader.</summary>
	/// <param name="document">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EVAL-020")]
	[InlineData("%profile data\na: (1)", 2, 4)]
	public Task Evaluate_ShouldRefuseFullSyntaxInADataDocument(string document, int line, int column)
		=> Evaluation.AssertErrorAsync(document, "GBLD0301", line, column);

	/// <summary>A full directive is accepted by the evaluator.</summary>
	/// <param name="document">The document.</param>
	/// <param name="expected">The data.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-EVAL-020")]
	[InlineData("%profile full\na: (1)", "a: 1")]
	public Task Evaluate_ShouldReadAFullDocument(string document, string expected)
		=> Evaluation.AssertDataAsync(document, expected);
}
