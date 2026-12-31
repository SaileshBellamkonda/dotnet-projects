// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions;

/// <summary>
/// Which documents of the full profile the grammar admits.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FullGrammarTests
{
	/// <summary>The words of an import are set apart, and a comment between them ends no line.</summary>
	/// <param name="document">The document.</param>
	/// <param name="expected">The diagnostic, or <see langword="null"/> when the document is read.</param>
	[Theory]
	[Trait("Case", "TC-IMPORT-007")]
	[InlineData("import \"a\" as b", null)]
	[InlineData("import/*c*/\"a\"/*c*/as/*c*/b", null)]
	[InlineData("import\"a\" as b", "GBLD0201@1:7")]
	[InlineData("import \"a\"as b", "GBLD0201@1:11")]
	[InlineData("import\n\"a\" as b", "GBLD0201@2:1")]
	[InlineData("import/*\n*/\"a\" as b", "GBLD0201@2:3")]
	[InlineData("import \"a\"\nas b", "GBLD0201@2:1")]
	[InlineData("import \"a\" as\nb", "GBLD0201@2:1")]
	[InlineData("let/*\n*/x: 1", "GBLD0201@2:3")]
	[InlineData("type/*\n*/T: int", "GBLD0201@2:3")]
	public void Read_ShouldSetTheWordsOfADeclarationApart(string document, string? expected)
		=> Assert.Equal(expected, Read(document));

	/// <summary>A reference with steps is a value, also when it is the whole document.</summary>
	/// <param name="document">The document.</param>
	/// <param name="expected">The diagnostic, or <see langword="null"/> when the document is read.</param>
	[Theory]
	[Trait("Case", "TC-EVAL-003")]
	[InlineData("a.b", null)]
	[InlineData("a.b.c // end\n", null)]
	[InlineData("b.b[\"q\"]", null)]
	[InlineData("if.t[0].u", null)]
	[InlineData("a.b {}", null)]
	[InlineData("a.b: 1", null)]
	[InlineData("a.b; c: 1", "GBLD0201@1:4")]
	[InlineData("c: 1\na.b", "GBLD0202@2:4")]
	[InlineData("a.b [0]", "GBLD0201@1:5")]
	[InlineData("a.\"b\"", "GBLD0202@1:6")]
	public void Read_ShouldTakeAReferenceAsTheRootValue(string document, string? expected)
		=> Assert.Equal(expected, Read(document));

	/// <summary>Where an operator can stand, a percent sign is the remainder, also before a letter.</summary>
	/// <param name="document">The document.</param>
	/// <param name="expected">The diagnostic, or <see langword="null"/> when the document is read.</param>
	[Theory]
	[Trait("Case", "TC-EXPR-005")]
	[InlineData("v: (a%b)", null)]
	[InlineData("v: (5 %b)", null)]
	[InlineData("v: (a.b%c%d)", null)]
	[InlineData("v: (a\n%lode)", null)]
	[InlineData("v: t\"${a%b}\"", null)]
	[InlineData("v: @x(a%b)", null)]
	[InlineData("v: (%b)", "GBLD0222@1:5")]
	[InlineData("v: 1\n%lode 1", "GBLD0222@2:1")]
	public void Read_ShouldTakeAPercentSignInAnExpressionAsTheRemainder(string document, string? expected)
		=> Assert.Equal(expected, Read(document));

	/// <summary>A removed declaration is read and dropped, so its name is not checked against other names.</summary>
	/// <param name="document">The document.</param>
	/// <param name="expected">The diagnostic, or <see langword="null"/> when the document is read.</param>
	[Theory]
	[Trait("Case", "TC-LEX-011")]
	[InlineData("/-type int: 3", null)]
	[InlineData("/- type string: int\ntype T: string", null)]
	[InlineData("type int: 3", "GBLD0414@1:6")]
	[InlineData("/-type T: ]", "GBLD0201@1:11")]
	public void Read_ShouldDropARemovedTypeDeclaration(string document, string? expected)
		=> Assert.Equal(expected, Read(document));

	/// <summary>A call names a function, so neither a reserved word, the root nor an indexed value is called.</summary>
	/// <param name="document">The document.</param>
	/// <param name="expected">The diagnostic, or <see langword="null"/> when the document is read.</param>
	[Theory]
	[Trait("Case", "TC-EXPR-001")]
	[InlineData("v: (a.b())", null)]
	[InlineData("v: (true())", "GBLD0201@1:9")]
	[InlineData("v: (null.a())", "GBLD0201@1:11")]
	[InlineData("v: ($())", "GBLD0201@1:6")]
	[InlineData("v: (a[0]())", "GBLD0201@1:9")]
	public void Read_ShouldCallOnlyAFunctionName(string document, string? expected)
		=> Assert.Equal(expected, Read(document));

	private static string? Read(string document)
	{
		Utf8LodeReader reader = new(Encoding.UTF8.GetBytes(document), new LodeReaderOptions { Profile = LodeProfile.Full })
		{
			Syntax = new DocumentParser(),
		};
		LodeDiagnostic? first = reader.ReadDocument().Diagnostics.Cast<LodeDiagnostic?>().FirstOrDefault();
		return first is { } diagnostic ? $"{diagnostic.Code}@{diagnostic.Line}:{diagnostic.Column}" : null;
	}
}
