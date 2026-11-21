// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Parsing;

/// <summary>
/// Tests of a template source that fails: an <see cref="IOException"/>, an <see cref="UnauthorizedAccessException"/>, an
/// <see cref="InvalidOperationException"/> and a <see cref="RegexMatchTimeoutException"/> are reported as <see cref="ParseStatus.Failed"/> and not
/// thrown, from the lookup and from the selection of a template by name; only the message of the catalog exception of the adapter is forwarded;
/// any other exception is not the parser's to catch.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ParserProviderFaultTests
{
	private const string FIXED_TEXT = "The template source could not be used.";
	private const string CATALOG_MESSAGE = "The template catalog of the source has errors: TX2010 at 1:1.";

	private static Exception Create(string kind) => kind switch
	{
		"IOException" => new IOException("cannot read " + ParsingTemplates.SECRET),
		"FileNotFoundException" => new FileNotFoundException("missing " + ParsingTemplates.SECRET),
		"DirectoryNotFoundException" => new DirectoryNotFoundException("no directory " + ParsingTemplates.SECRET),
		"UnauthorizedAccessException" => new UnauthorizedAccessException("denied " + ParsingTemplates.SECRET),
		"InvalidOperationException" => new InvalidOperationException("broken " + ParsingTemplates.SECRET),
		"ObjectDisposedException" => new ObjectDisposedException(ParsingTemplates.SECRET),
		"RegexMatchTimeoutException" => new RegexMatchTimeoutException(ParsingTemplates.SECRET, "pattern", TimeSpan.FromSeconds(1)),
		_ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The test names no such exception."),
	};

	private static TextExtractCliOutputParser ParserThatFailsWith(string kind) => new(new FaultingTemplateProvider(() => Create(kind)));

	private static ParseOutcome ByLookup(string kind) => ParserThatFailsWith(kind).TryParse("p", "c", "x\n");

	private static ParseOutcome ByName(string kind) => ParserThatFailsWith(kind).TryParse("p", "c", "x\n", templateName: "t");

	/// <summary>An exception of the template source is a failed parse of the lookup, with no record and without the text of the exception.</summary>
	[Theory]
	[InlineData("IOException")]
	[InlineData("FileNotFoundException")]
	[InlineData("DirectoryNotFoundException")]
	[InlineData("UnauthorizedAccessException")]
	[InlineData("InvalidOperationException")]
	[InlineData("ObjectDisposedException")]
	[InlineData("RegexMatchTimeoutException")]
	public void TryParse_SourceThatFailsOnTheLookup_IsFailedWithoutTheExceptionText(string kind)
	{
		// Arrange & Act
		ParseOutcome outcome = ByLookup(kind);

		// Assert
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.Empty(outcome.Records);
		Assert.False(string.IsNullOrWhiteSpace(outcome.Error));
		Assert.DoesNotContain(ParsingTemplates.SECRET, outcome.Error, StringComparison.Ordinal);
	}

	/// <summary>An exception of the template source is a failed parse when a template is selected by name too.</summary>
	[Theory]
	[InlineData("IOException")]
	[InlineData("FileNotFoundException")]
	[InlineData("DirectoryNotFoundException")]
	[InlineData("UnauthorizedAccessException")]
	[InlineData("InvalidOperationException")]
	[InlineData("ObjectDisposedException")]
	[InlineData("RegexMatchTimeoutException")]
	public void TryParse_SourceThatFailsOnTheName_IsFailedWithoutTheExceptionText(string kind)
	{
		// Arrange & Act
		ParseOutcome outcome = ByName(kind);

		// Assert
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.Empty(outcome.Records);
		Assert.False(string.IsNullOrWhiteSpace(outcome.Error));
		Assert.DoesNotContain(ParsingTemplates.SECRET, outcome.Error, StringComparison.Ordinal);
	}

	/// <summary>An <see cref="InvalidOperationException"/> that the adapter did not create gets the fixed text, whatever its message says, in both paths.</summary>
	[Theory]
	[InlineData("InvalidOperationException")]
	[InlineData("ObjectDisposedException")]
	public void TryParse_InvalidOperationOfASource_GivesTheFixedText(string kind)
	{
		// Arrange & Act
		ParseOutcome byLookup = ByLookup(kind);
		ParseOutcome byName = ByName(kind);

		// Assert
		Assert.Equal(FIXED_TEXT, byLookup.Error);
		Assert.Equal(FIXED_TEXT, byName.Error);
	}

	/// <summary>The message of the catalog exception of the adapter is forwarded, because it holds only descriptions, codes and positions.</summary>
	[Fact]
	public void TryParse_CatalogExceptionOfTheAdapter_ForwardsItsMessage()
	{
		// Arrange
		TextExtractCliOutputParser parser = new(new FaultingTemplateProvider(static () => new TemplateCatalogException(CATALOG_MESSAGE)));

		// Act
		ParseOutcome byLookup = parser.TryParse("p", "c", "x\n", cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome byName = parser.TryParse("p", "c", "x\n", templateName: "t", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Failed, byLookup.Status);
		Assert.Contains(CATALOG_MESSAGE, byLookup.Error, StringComparison.Ordinal);
		Assert.Equal(ParseStatus.Failed, byName.Status);
		Assert.Contains(CATALOG_MESSAGE, byName.Error, StringComparison.Ordinal);
	}

	/// <summary>An exception that the contract of a provider does not list is a defect of the provider and is not caught.</summary>
	[Fact]
	public void TryParse_ExceptionThatIsNotListed_Propagates()
	{
		// Arrange
		TextExtractCliOutputParser parser = new(new FaultingTemplateProvider(static () => new FormatException("defect")));

		// Act & Assert
		Assert.Throws<FormatException>(() => parser.TryParse("p", "c", "x\n", cancellationToken: TestContext.Current.CancellationToken));
		Assert.Throws<FormatException>(() => parser.TryParse("p", "c", "x\n", templateName: "t", cancellationToken: TestContext.Current.CancellationToken));
	}

	/// <summary>An <see cref="InvalidOperationException"/> of the engine run is a defect and not a failure of the template source, so it is not caught, from the lookup or by name.</summary>
	[Fact]
	public void TryParse_InvalidOperationOfTheEngineRun_Propagates()
	{
		// Arrange
		TextExtractCliOutputParser parser = new(TypedTemplates.SingleTypeProvider("int"))
		{
			Extract = static (_, _, _, _) => throw new InvalidOperationException("defect"),
		};

		// Act & Assert
		Assert.Throws<InvalidOperationException>(() => parser.TryParse("lab_os", "show one", "a 1\n", cancellationToken: TestContext.Current.CancellationToken));
		Assert.Throws<InvalidOperationException>(() => parser.TryParse("lab_os", "show one", "a 1\n", templateName: "one_typed", cancellationToken: TestContext.Current.CancellationToken));
	}

	/// <summary>A failure of the source does not poison the parser: the next call with a working source is not affected, and the failure is reported again.</summary>
	[Fact]
	public void TryParse_SourceThatFailsEveryTime_IsReportedEveryTime()
	{
		// Arrange
		TextExtractCliOutputParser parser = ParserThatFailsWith("IOException");

		// Act
		ParseOutcome first = parser.TryParse("p", "c", "x\n", cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome second = parser.TryParse("p", "c", "x\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Failed, first.Status);
		Assert.Equal(ParseStatus.Failed, second.Status);
		Assert.Equal(first.Error, second.Error);
	}
}
