// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Parsing;

/// <summary>
/// Tests of the arguments of <see cref="TextExtractCliOutputParser"/>: the guards, the host name that is not used, and the template name that
/// selects a template only when it is not blank.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ParserArgumentTests
{
	/// <summary>A null provider is refused with the name of the parameter.</summary>
	[Fact]
	public void Constructor_NullProvider_ThrowsArgumentNullException()
	{
		// Arrange & Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => new TextExtractCliOutputParser(null!));

		// Assert
		Assert.Equal("provider", exception.ParamName);
	}

	/// <summary>Options without limits are refused when the parser is created, and not at the first parse.</summary>
	[Fact]
	public void Constructor_NullLimits_ThrowsArgumentNullException()
	{
		// Arrange
		ExtractOptions options = new() { Limits = null! };

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => new TextExtractCliOutputParser(InMemoryTemplates.Provider(), options));

		// Assert
		Assert.Equal("Limits", exception.ParamName);
	}

	/// <summary>A limit of zero or less is refused when the parser is created, with the name of the limit, so that a parse never throws for it.</summary>
	/// <param name="limit">The limit that is set.</param>
	/// <param name="value">The value of the limit.</param>
	[Theory]
	[InlineData("MaxInputChars", 0)]
	[InlineData("MaxInputChars", -1)]
	[InlineData("MaxLineChars", 0)]
	[InlineData("MaxLineChars", -1)]
	[InlineData("MaxRecords", 0)]
	[InlineData("MaxRecords", -1)]
	public void Constructor_LimitOfZeroOrLess_ThrowsArgumentOutOfRangeException(string limit, int value)
	{
		// Arrange
		ExtractOptions options = new() { Limits = LimitsWith(limit, value) };

		// Act
		ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(() => new TextExtractCliOutputParser(InMemoryTemplates.Provider(), options));

		// Assert
		Assert.Equal(limit, exception.ParamName);
	}

	/// <summary>An outcome has no place for a trace, which holds device text, nor for drift signals, so options that ask for one are refused.</summary>
	/// <param name="trace">Whether the options ask for a trace; otherwise they ask for the drift signals.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Constructor_OptionsThatAskForATraceOrDrift_ThrowsArgumentException(bool trace)
	{
		// Arrange
		ExtractOptions options = trace ? new() { Trace = new ExtractTraceOptions() } : new() { Drift = new ExtractDriftOptions() };

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => new TextExtractCliOutputParser(InMemoryTemplates.Provider(), options));

		// Assert
		Assert.Equal("options", exception.ParamName);
	}

	private static ExtractLimits LimitsWith(string limit, int value) => limit switch
	{
		"MaxInputChars" => ExtractLimits.Default with { MaxInputChars = value },
		"MaxLineChars" => ExtractLimits.Default with { MaxLineChars = value },
		"MaxRecords" => ExtractLimits.Default with { MaxRecords = value },
		_ => throw new ArgumentOutOfRangeException(nameof(limit), limit, "Not a limit."),
	};

	/// <summary>A null platform, command or output is refused with the name of the parameter, before the provider is asked anything.</summary>
	[Fact]
	public void TryParse_NullPlatformCommandOrOutput_ThrowsArgumentNullExceptionBeforeAskingTheProvider()
	{
		// Arrange
		ProbeTemplateProvider provider = new(InMemoryTemplates.Provider());
		TextExtractCliOutputParser parser = new(provider);

		// Act
		ArgumentNullException platform = Assert.Throws<ArgumentNullException>(() => parser.TryParse(null!, "show interfaces", "x", cancellationToken: TestContext.Current.CancellationToken));
		ArgumentNullException command = Assert.Throws<ArgumentNullException>(() => parser.TryParse(ParsingTemplates.PLATFORM, null!, "x", cancellationToken: TestContext.Current.CancellationToken));
		ArgumentNullException output = Assert.Throws<ArgumentNullException>(() => parser.TryParse(ParsingTemplates.PLATFORM, "show interfaces", null!, cancellationToken: TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal("platform", platform.ParamName);
		Assert.Equal("command", command.ParamName);
		Assert.Equal("rawOutput", output.ParamName);
		Assert.Equal(0, provider.FindCalls);
		Assert.Equal(0, provider.GetTemplateCalls);
	}

	/// <summary>The host name is not used: the outcome is the same without it, with a name and with an empty one.</summary>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("core-sw-01")]
	public void TryParse_Hostname_DoesNotChangeTheOutcome(string? hostname)
	{
		// Arrange
		TextExtractCliOutputParser parser = InMemoryTemplates.Parser();
		string expected = OutcomeSnapshot.Of(parser.TryParse(ParsingTemplates.PLATFORM, "show interfaces", ParsingTemplates.INTERFACES_OUTPUT, cancellationToken: TestContext.Current.CancellationToken));

		// Act
		ParseOutcome outcome = parser.TryParse(ParsingTemplates.PLATFORM, "show interfaces", ParsingTemplates.INTERFACES_OUTPUT, hostname, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(expected, OutcomeSnapshot.Of(outcome));
	}

	/// <summary>A template name that is null, empty or blank is the same as none: the template is looked up by platform and command.</summary>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData("\t \r\n")]
	public void TryParse_BlankTemplateName_LooksTheTemplateUpByPlatformAndCommand(string? templateName)
	{
		// Arrange
		ProbeTemplateProvider provider = new(InMemoryTemplates.Provider());
		TextExtractCliOutputParser parser = new(provider);

		// Act
		ParseOutcome outcome = parser.TryParse(ParsingTemplates.PLATFORM, "show interfaces", ParsingTemplates.INTERFACES_OUTPUT, templateName: templateName, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(2, outcome.Records.Count);
		Assert.Equal(1, provider.FindCalls);
		Assert.Equal(0, provider.GetTemplateCalls);
	}

	/// <summary>An empty platform and an empty command are looked up as they are and match no entry.</summary>
	[Fact]
	public void TryParse_EmptyPlatformAndCommand_IsTemplateNotFound()
	{
		// Arrange
		TextExtractCliOutputParser parser = InMemoryTemplates.Parser();

		// Act
		ParseOutcome outcome = parser.TryParse(string.Empty, string.Empty, string.Empty, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Empty(outcome.Records);
	}

	/// <summary>The parser is an <see cref="ICliOutputParser"/>, so it can be registered as the output parser of NetTiller.</summary>
	[Fact]
	public void Parser_Type_IsACliOutputParser()
	{
		// Arrange & Act
		ICliOutputParser parser = InMemoryTemplates.Parser();

		// Assert
		Assert.IsType<TextExtractCliOutputParser>(parser);
	}
}
