// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Testing;

namespace GoldBull.Lode.Reading;

/// <summary>
/// Tests of directives and versions.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DirectiveTests
{
	/// <summary>A document without a header is version 1.0.</summary>
	/// <param name="text">The document.</param>
	[Theory]
	[Trait("Case", "TC-DIR-001")]
	[Trait("Category", "Pending")]
	[InlineData("a: 1")]
	public void Read_ShouldDefaultToVersionOne(string text)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData("{a: 1}");
		Assert.Equal(new Version(1, 0), outcome.Version);
	}

	/// <summary>The minor version may be left out.</summary>
	/// <param name="text">The document.</param>
	[Theory]
	[Trait("Case", "TC-DIR-002")]
	[Trait("Category", "Pending")]
	[InlineData("%lode 1\na: 1")]
	[InlineData("%lode 1.0\na: 1")]
	public void Read_ShouldReadVersionHeaders(string text)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData("{a: 1}");
		Assert.Equal(new Version(1, 0), outcome.Version);
	}

	/// <summary>A newer minor version is refused by default.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-DIR-003")]
	[Trait("Category", "Pending")]
	[InlineData("%lode 1.1\na: 1", 1, 7)]
	public void Read_ShouldRefuseANewerMinorVersion(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0225", line, column);
	}

	/// <summary>A lenient reader warns and reads.</summary>
	[Fact]
	[Trait("Case", "TC-DIR-004")]
	[Trait("Category", "Pending")]
	public void Read_ShouldAcceptANewerMinorVersionLeniently()
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read("%lode 1.1\na: 1", () => new LodeReaderOptions { Lenient = true });

		// Assert
		outcome.AssertDiagnostics(("GBLD0602", 1, 7));
		Assert.Equal(LodeDiagnosticSeverity.Warning, outcome.Diagnostics[0].Severity);
		Assert.Equal("{a: 1}", LodeNotation.Of(Assert.IsAssignableFrom<LodeNode>(outcome.Result.Document)));
	}

	/// <summary>Lenient reading does not accept unknown directives.</summary>
	[Fact]
	[Trait("Case", "TC-DIR-004")]
	[Trait("Category", "Pending")]
	public void Read_ShouldStillRefuseAnUnknownDirectiveLeniently()
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read("%lode 1.1\n%future x\na: 1", () => new LodeReaderOptions { Lenient = true });

		// Assert
		outcome.AssertDiagnostics(("GBLD0602", 1, 7), ("GBLD0220", 2, 1));
		Assert.Null(outcome.Result.Document);
	}

	/// <summary>Another major version is refused, lenient or not.</summary>
	/// <param name="lenient">Whether the reader is lenient.</param>
	[Theory]
	[Trait("Case", "TC-DIR-005")]
	[Trait("Category", "Pending")]
	[InlineData(false)]
	[InlineData(true)]
	public void Read_ShouldRefuseAnotherMajorVersion(bool lenient)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read("%lode 2\na: 1", () => new LodeReaderOptions { Lenient = lenient });

		// Assert
		outcome.AssertError("GBLD0226", 1, 7);
	}

	/// <summary>The argument of the version header is a version.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-DIR-006")]
	[Trait("Category", "Pending")]
	[InlineData("%lode one", 1, 7)]
	[InlineData("%lode 01", 1, 7)]
	[InlineData("%lode 1.", 1, 7)]
	public void Read_ShouldRefuseAMalformedVersion(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0224", line, column);
	}

	/// <summary>The version header needs its argument.</summary>
	[Fact]
	[Trait("Case", "TC-DIR-006")]
	[Trait("Category", "Pending")]
	public void Read_ShouldRefuseAVersionHeaderWithoutArgument()
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read("%lode");

		// Assert
		Assert.Null(outcome.Result.Document);
		LodeDiagnostic diagnostic = Assert.Single(outcome.Diagnostics);
		Assert.Equal(("GBLD0224", 1), (diagnostic.Code, diagnostic.Line));
	}

	/// <summary>The data profile can be declared.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-DIR-007")]
	[Trait("Category", "Pending")]
	[InlineData("%profile data\nretries: 3", "{retries: 3}")]
	public void Read_ShouldReadADocumentThatDeclaresTheDataProfile(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>A document cannot widen the profile of the program.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-DIR-007")]
	[Trait("Category", "Pending")]
	[InlineData("%profile full\nretries: 3", 1, 1)]
	public void Read_ShouldRefuseAFullProfileDocumentWithTheDataProfile(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0301", line, column);
	}

	/// <summary>There are two profiles.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-DIR-008")]
	[Trait("Category", "Pending")]
	[InlineData("%profile fast", 1, 10)]
	public void Read_ShouldRefuseAnUnknownProfile(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0224", line, column);
	}

	/// <summary>Only known directives are accepted.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-DIR-009")]
	[Trait("Category", "Pending")]
	[InlineData("%include \"a\"\na: 1", 1, 1)]
	public void Read_ShouldRefuseAnUnknownDirective(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0220", line, column);
	}

	/// <summary>A directive appears once.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-DIR-010")]
	[Trait("Category", "Pending")]
	[InlineData("%profile data\n%profile data", 2, 1)]
	public void Read_ShouldRefuseADirectiveGivenTwice(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0221", line, column);
	}

	/// <summary>Directives stand before the first entry.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-DIR-011")]
	[Trait("Category", "Pending")]
	[InlineData("a: 1\n%profile data", 2, 1)]
	public void Read_ShouldRefuseADirectiveAfterAnEntry(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0222", line, column);
	}

	/// <summary>The version header is the first directive.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-DIR-012")]
	[Trait("Category", "Pending")]
	[InlineData("%profile data\n%lode 1", 2, 1)]
	public void Read_ShouldRefuseAVersionHeaderThatIsNotFirst(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0223", line, column);
	}

	/// <summary>The reader records the schema and its pin and loads nothing.</summary>
	[Fact]
	[Trait("Case", "TC-DIR-013")]
	[Trait("Category", "Pending")]
	public void Read_ShouldRecordTheSchemaDirectiveWithoutLoadingIt()
	{
		// Arrange
		string pin = new('0', 64);

		// Act
		LodeReadOutcome outcome = LodeInput.Read("%schema \"./a.schema.lode#Config\" sha256:" + pin + "\na: 1");

		// Assert
		outcome.AssertData("{a: 1}");
		Assert.Equal("./a.schema.lode#Config", outcome.SchemaReference);
		Assert.Equal(pin, outcome.SchemaPin);
		Assert.Equal(new Version(1, 0), outcome.Version);
		Assert.Equal(LodeProfile.Data, outcome.Profile);
	}

	/// <summary>The schema is a string with an optional pin of 64 digits.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-DIR-014")]
	[Trait("Category", "Pending")]
	[InlineData("%schema a.lode", 1, 9)]
	[InlineData("%schema \"a\" sha256:abc", 1, 13)]
	public void Read_ShouldRefuseAnInvalidSchemaArgument(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0224", line, column);
	}

	/// <summary>Comments may stand between directives and entries.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-DIR-015")]
	[Trait("Category", "Pending")]
	[InlineData("// c\n%lode 1 // d\n/* e */\na: 1", "{a: 1}")]
	public void Read_ShouldAllowCommentsAroundDirectives(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}
}
