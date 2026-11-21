// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Conformance;

namespace GoldBull.NetTiller.Templates.TextExtract.Parsing;

/// <summary>
/// Tests of the selection of a template by name: the platform and the command are not consulted, a name that the provider does not know is
/// <see cref="ParseStatus.TemplateNotFound"/> without the name in the error text, and a template with errors or an extraction that fails is
/// <see cref="ParseStatus.Failed"/>.
/// </summary>
/// <param name="conformance">The parser over the default templates of the umbrella package, shared by the cases of this class.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ParserNamedTemplateTests(ConformanceParser conformance) : IClassFixture<ConformanceParser>
{
	private const string IGNORED = "ignored";

	/// <summary>A template of the Cisco pack selected by name parses the output whatever the platform and the command say, with the records of the lookup.</summary>
	[Fact]
	public void TryParse_BundledTemplateByName_IgnoresPlatformAndCommand()
	{
		// Arrange
		string expected = OutcomeSnapshot.Of(conformance.Parser.TryParse(BundleSamples.PLATFORM, BundleSamples.VERSION_COMMAND, BundleSamples.SHOW_VERSION, cancellationToken: TestContext.Current.CancellationToken));

		// Act
		ParseOutcome outcome = conformance.Parser.TryParse(IGNORED, IGNORED, BundleSamples.SHOW_VERSION, templateName: "cisco_ios_show_version", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(expected, OutcomeSnapshot.Of(outcome));
	}

	/// <summary>A named template is read with <see cref="ITextExtractTemplateProvider.GetTemplate"/> only; the lookup by platform and command is not asked.</summary>
	[Fact]
	public void TryParse_NamedTemplate_AsksTheProviderForTheNameAndNotForTheLookup()
	{
		// Arrange
		ProbeTemplateProvider provider = new(InMemoryTemplates.Provider());
		TextExtractCliOutputParser parser = new(provider);

		// Act
		ParseOutcome outcome = parser.TryParse(IGNORED, IGNORED, ParsingTemplates.INTERFACES_OUTPUT, templateName: ParsingTemplates.INTERFACES, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(2, outcome.Records.Count);
		Assert.Equal(0, provider.FindCalls);
		Assert.Equal(1, provider.GetTemplateCalls);
	}

	/// <summary>A template that is named runs on its own, as a set of one template, with the lower-case keys of every other parse.</summary>
	[Fact]
	public void TryParse_NamedTemplate_ReturnsTheRecordsOfThatTemplateOnly()
	{
		// Arrange
		TextExtractCliOutputParser parser = InMemoryTemplates.Parser();

		// Act
		ParseOutcome named = parser.TryParse(IGNORED, IGNORED, ParsingTemplates.JOINED_OUTPUT, templateName: ParsingTemplates.BASE, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, named.Status);
		ParsedRecord first = named.Records[0];
		Assert.Equal(["id", "name"], first.Values.Keys.Order(StringComparer.Ordinal));
		Assert.Empty(first.ListValues);
	}

	/// <summary>A name that the provider does not know is <see cref="ParseStatus.TemplateNotFound"/>, and the error text does not echo the name.</summary>
	[Fact]
	public void TryParse_UnknownTemplateName_IsTemplateNotFoundWithoutTheNameInTheError()
	{
		// Arrange
		string name = "unknown-" + ParsingTemplates.SECRET;

		// Act
		ParseOutcome outcome = InMemoryTemplates.Parser().TryParse(ParsingTemplates.PLATFORM, "show interfaces", ParsingTemplates.INTERFACES_OUTPUT, templateName: name, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Empty(outcome.Records);
		Assert.NotNull(outcome.Error);
		Assert.DoesNotContain(ParsingTemplates.SECRET, outcome.Error, StringComparison.Ordinal);
	}

	/// <summary>A name that is not a template name (a path, dots, a blank inside) is <see cref="ParseStatus.TemplateNotFound"/> and cannot reach the file system.</summary>
	[Theory]
	[InlineData("../x")]
	[InlineData("..\\x")]
	[InlineData("a/b")]
	[InlineData("..")]
	[InlineData("x y")]
	[InlineData("-leading-dash")]
	public void TryParse_InvalidTemplateName_IsTemplateNotFound(string name)
	{
		// Arrange
		TextExtractCliOutputParser parser = InMemoryTemplates.Parser();

		// Act
		ParseOutcome inMemory = parser.TryParse(IGNORED, IGNORED, ParsingTemplates.INTERFACES_OUTPUT, templateName: name, cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome bundled = conformance.Parser.TryParse(IGNORED, IGNORED, BundleSamples.SHOW_VERSION, templateName: name, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, inMemory.Status);
		Assert.Equal(ParseStatus.TemplateNotFound, bundled.Status);
		Assert.Empty(inMemory.Records);
		Assert.Empty(bundled.Records);
	}

	/// <summary>A named template that has errors is <see cref="ParseStatus.Failed"/>, and the error text names the template and the code of the error.</summary>
	[Fact]
	public void TryParse_NamedTemplateWithErrors_IsFailedNamingTheTemplateAndTheCode()
	{
		// Arrange & Act
		ParseOutcome outcome = InMemoryTemplates.Parser().TryParse(IGNORED, IGNORED, ParsingTemplates.INTERFACES_OUTPUT, templateName: ParsingTemplates.BROKEN, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.Empty(outcome.Records);
		Assert.NotNull(outcome.Error);
		Assert.Contains(ParsingTemplates.BROKEN, outcome.Error, StringComparison.Ordinal);
		Assert.Contains(DiagnosticCodes.TX0003, outcome.Error, StringComparison.Ordinal);
	}

	/// <summary>A named template whose extraction fails is <see cref="ParseStatus.Failed"/> with the code of the failure and without a line of the output.</summary>
	[Fact]
	public void TryParse_NamedTemplateThatAborts_IsFailedWithoutTheOutputInTheError()
	{
		// Arrange
		string output = "a ok\n" + ParsingTemplates.SECRET + "\n";

		// Act
		ParseOutcome outcome = InMemoryTemplates.Parser().TryParse(IGNORED, IGNORED, output, templateName: ParsingTemplates.ABORTING, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.Empty(outcome.Records);
		Assert.NotNull(outcome.Error);
		Assert.Contains(DiagnosticCodes.TX1001, outcome.Error, StringComparison.Ordinal);
		Assert.Contains(ParsingTemplates.ABORTING, outcome.Error, StringComparison.Ordinal);
		Assert.DoesNotContain(ParsingTemplates.SECRET, outcome.Error, StringComparison.Ordinal);
	}

	/// <summary>A named template that produces no record is <see cref="ParseStatus.Failed"/> and the error text names it.</summary>
	[Fact]
	public void TryParse_NamedTemplateWithoutRecords_IsFailedNamingTheTemplate()
	{
		// Arrange & Act
		ParseOutcome outcome = InMemoryTemplates.Parser().TryParse(IGNORED, IGNORED, "some text\n", templateName: ParsingTemplates.UNMATCHED, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.Empty(outcome.Records);
		Assert.NotNull(outcome.Error);
		Assert.Contains(ParsingTemplates.UNMATCHED, outcome.Error, StringComparison.Ordinal);
		Assert.Contains(DiagnosticCodes.TX1010, outcome.Error, StringComparison.Ordinal);
	}

	/// <summary>A column that no template of the set declares counts as text, so its typed neighbours keep their types.</summary>
	[Fact]
	public void DeclaredTypes_ColumnWithoutADeclaringTemplate_IsText()
	{
		// Arrange
		TextExtractTemplate template = TypedTemplates.SingleTypeProvider("int").GetTemplate("one_typed").Template!;
		TemplateSet set = TemplateSet.Create("one_typed", [template], ["one_typed"]).Set!;

		// Act
		FieldType[]? declared = TextExtractCliOutputParser.DeclaredTypes(set, ["UNDECLARED", "VALUE"]);

		// Assert
		Assert.Equal([FieldType.Text, FieldType.Int], declared);
	}
}
