// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Testing;

namespace GoldBull.Lode.Diagnostics;

/// <summary>
/// Tests of diagnostics.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DiagnosticTests
{
	/// <summary>There is one constant for each code and no other.</summary>
	[Fact]
	[Trait("Case", "TC-DIAG-001")]
	public void DiagnosticCodes_ShouldHoldExactlyTheCodesOfTheCatalogue()
	{
		// Arrange
		string[] expected = [.. DiagnosticCatalogue.Rows.Select(r => r.Data.Item1).Order(StringComparer.Ordinal)];

		// Act
		string[] constants = [.. typeof(DiagnosticCodes).GetFields().Where(f => f.IsLiteral).Select(f => f.GetRawConstantValue()).OfType<string>().Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(expected, constants);
	}

	/// <summary>Each code has the severity and the message template of the catalogue.</summary>
	/// <param name="code">The expected code.</param>
	/// <param name="severity">The expected severity.</param>
	/// <param name="template">The expected message template.</param>
	[Theory]
	[Trait("Case", "TC-DIAG-001")]
	[MemberData(nameof(DiagnosticCatalogue.Rows), MemberType = typeof(DiagnosticCatalogue))]
	public void DiagnosticFactory_ShouldDescribeEveryCode(string code, LodeDiagnosticSeverity severity, string template)
	{
		// Act
		(LodeDiagnosticSeverity Severity, string Template) description = LodeInput.Attempt(() => DiagnosticFactory.Describe(code));

		// Assert
		Assert.Equal((severity, template), description);
	}

	/// <summary>A diagnostic carries its position, excerpt and source.</summary>
	[Fact]
	[Trait("Case", "TC-DIAG-002")]
	[Trait("Category", "Pending")]
	public void Read_ShouldFillEveryMemberOfADiagnostic()
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read("a: 1\na: 2", () => new LodeReaderOptions { SourceName = "doc.lode" });

		// Assert
		LodeDiagnostic diagnostic = outcome.AssertError("GBLD0302", 2, 1);
		Assert.Equal("duplicate key a", diagnostic.Message);
		Assert.Equal(5, diagnostic.ByteOffset);
		Assert.Equal("a: 2", diagnostic.Excerpt);
		Assert.Equal("doc.lode", diagnostic.Source);
	}

	/// <summary>A character outside the basic plane counts twice and a tab once.</summary>
	[Fact]
	[Trait("Case", "TC-DIAG-003")]
	[Trait("Category", "Pending")]
	public void Read_ShouldCountColumnsInUtf16CodeUnits()
	{
		// Act
		LodeReadOutcome emoji = LodeInput.Read("a: \"\U0001f600\" x");
		LodeReadOutcome tabs = LodeInput.Read("a:\t\t^");

		// Assert
		Assert.Equal(10, emoji.AssertError("GBLD0203", 1, 9).ByteOffset);
		tabs.AssertError("GBLD0101", 1, 5);
	}

	/// <summary>CR LF is one line ending and the excerpt stops before it.</summary>
	[Fact]
	[Trait("Case", "TC-DIAG-004")]
	[Trait("Category", "Pending")]
	public void Read_ShouldPositionAfterCarriageReturnLineFeed()
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read("a: 1\r\na: 2");

		// Assert
		LodeDiagnostic diagnostic = outcome.AssertError("GBLD0302", 2, 1);
		Assert.Equal((6, "a: 2"), (diagnostic.ByteOffset, diagnostic.Excerpt));
	}

	/// <summary>The excerpt is bounded and splits no surrogate pair.</summary>
	[Fact]
	[Trait("Case", "TC-DIAG-005")]
	[Trait("Category", "Pending")]
	public void Read_ShouldCutTheExcerptAtEightyCodeUnits()
	{
		// Act
		LodeReadOutcome plain = LodeInput.Read("a: ^" + new string('x', 200));
		LodeReadOutcome pair = LodeInput.Read("a: ^" + new string('x', 78) + "\U0001f600y");

		// Assert
		Assert.Equal("^" + new string('x', 79), plain.AssertError("GBLD0101", 1, 4).Excerpt);
		Assert.Equal("^" + new string('x', 78), pair.AssertError("GBLD0101", 1, 4).Excerpt);
	}

	/// <summary>An excerpt cannot reorder or move the text around it.</summary>
	[Fact]
	[Trait("Case", "TC-DIAG-006")]
	[Trait("Category", "Pending")]
	public void Read_ShouldReplaceControlAndBidiCharactersInTheExcerpt()
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read("a: ^\t\u202e");

		// Assert
		Assert.Equal("^??", outcome.AssertError("GBLD0101", 1, 4).Excerpt);
	}

	/// <summary>Text from the document is cut in a message.</summary>
	[Fact]
	[Trait("Case", "TC-DIAG-007")]
	[Trait("Category", "Pending")]
	public void Read_ShouldCutALongPlaceholder()
	{
		// Arrange
		string key = new('k', 100);

		// Act
		LodeReadOutcome outcome = LodeInput.Read(key + ": 1\n" + key + ": 2");

		// Assert
		Assert.Equal("duplicate key " + new string('k', 64) + "...", outcome.AssertError("GBLD0302", 2, 1).Message);
	}

	/// <summary>Bidi controls in comments and strings warn and stay in the data.</summary>
	[Fact]
	[Trait("Case", "TC-DIAG-008")]
	[Trait("Category", "Pending")]
	public void Read_ShouldWarnAboutBidiControlCharacters()
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read("// \u202ex\na: \"\u2066y\"");

		// Assert
		outcome.AssertDiagnostics(("GBLD0601", 1, 4), ("GBLD0601", 2, 5));
		Assert.All(outcome.Diagnostics, d => Assert.Equal(LodeDiagnosticSeverity.Warning, d.Severity));
		Assert.Equal("{a: \"\u2066y\"}", LodeNotation.Of(Assert.IsAssignableFrom<LodeNode>(outcome.Result.Document)));
	}

	/// <summary>Warnings found before the error are returned, in order.</summary>
	[Fact]
	[Trait("Case", "TC-DIAG-009")]
	[Trait("Category", "Pending")]
	public void Read_ShouldKeepTheWarningsBeforeAnError()
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read("// \u202e\na: ^");

		// Assert
		outcome.AssertDiagnostics(("GBLD0601", 1, 4), ("GBLD0101", 2, 4));
		Assert.Null(outcome.Result.Document);
	}

	/// <summary>A last warning without position says that diagnostics were dropped.</summary>
	[Fact]
	[Trait("Case", "TC-DIAG-010")]
	[Trait("Category", "Pending")]
	public void Read_ShouldDropDiagnosticsBeyondTheLimit()
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read("// \u200e\u200e\u200e\na: 1", () => new LodeReaderOptions { Limits = new LodeLimits { MaxDiagnostics = 2 } });

		// Assert
		outcome.AssertDiagnostics(("GBLD0601", 1, 4), ("GBLD0601", 1, 5), ("GBLD0024", 0, 0));
		LodeDiagnostic dropped = outcome.Diagnostics[2];
		Assert.Equal((-1, string.Empty), (dropped.ByteOffset, dropped.Excerpt));
		Assert.NotNull(outcome.Result.Document);
	}

	/// <summary>The error is never the diagnostic that is dropped.</summary>
	[Fact]
	[Trait("Case", "TC-DIAG-011")]
	[Trait("Category", "Pending")]
	public void Read_ShouldLetAnErrorReplaceAKeptWarning()
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read("// \u200e\na: ^", () => new LodeReaderOptions { Limits = new LodeLimits { MaxDiagnostics = 1 } });

		// Assert
		outcome.AssertDiagnostics(("GBLD0101", 2, 4), ("GBLD0024", 0, 0));
		Assert.Null(outcome.Result.Document);
	}
}
