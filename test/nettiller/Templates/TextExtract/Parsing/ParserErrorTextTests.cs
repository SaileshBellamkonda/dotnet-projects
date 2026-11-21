// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Conformance;

namespace GoldBull.NetTiller.Templates.TextExtract.Parsing;

/// <summary>
/// Tests of the rule that an outcome without records never holds a line of the device output: a secret in the output must not come back in the error
/// of any failure, nor in any other member, over in-memory templates and over the real templates of the packs of the vendors, whichever way the outcome arises.
/// </summary>
/// <param name="conformance">The parser over the default templates of the umbrella package, shared by the cases of this class.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ParserErrorTextTests(ConformanceParser conformance) : IClassFixture<ConformanceParser>
{
	private static (string Command, string Output, TemplateOptions? Options) Case(string kind) => kind switch
	{
		"abort" => ("show abort", "a ok\n" + ParsingTemplates.SECRET + "\n", null),
		"abort-first-line" => ("show abort", ParsingTemplates.SECRET, null),
		"unmatched" => ("show unmatched", ParsingTemplates.SECRET + " is on this line\n", null),
		"quiet" => ("show quiet", ParsingTemplates.SECRET + "\n", null),
		"line-limit" => ("show interfaces", ParsingTemplates.SECRET + new string('x', 70_000) + "\n", null),
		"timeout" => ("show slow", ParsingTemplates.SECRET + "\n" + ParsingTemplates.SLOW_OUTPUT, TemplateOptions.Default with { MatchTimeout = TimeSpan.FromMilliseconds(100) }),
		_ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The test names no such case."),
	};

	/// <summary>A secret in the output does not come back in any member of an outcome without records, whichever way the outcome arose.</summary>
	/// <param name="kind">The case.</param>
	/// <param name="status">The status the case gives; only a failure has an error text.</param>
	[Theory]
	[InlineData("abort", ParseStatus.Failed)]
	[InlineData("abort-first-line", ParseStatus.Failed)]
	[InlineData("unmatched", ParseStatus.Failed)]
	[InlineData("quiet", ParseStatus.Empty)]
	[InlineData("line-limit", ParseStatus.Failed)]
	[InlineData("timeout", ParseStatus.Failed)]
	public void TryParse_SecretInTheOutput_IsNotInAnOutcomeWithoutRecords(string kind, ParseStatus status)
	{
		// Arrange
		(string command, string output, TemplateOptions? options) = Case(kind);

		// Act
		ParseOutcome outcome = InMemoryTemplates.Parser(options).TryParse(ParsingTemplates.PLATFORM, command, output, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(status, outcome.Status);
		Assert.Equal(status == ParseStatus.Failed, outcome.Error is not null);
		Assert.Empty(outcome.Records);
		Assert.DoesNotContain(ParsingTemplates.SECRET, OutcomeSnapshot.Of(outcome), StringComparison.Ordinal);
	}

	/// <summary>
	/// The abort rule of a template of the Cisco pack quotes the line in the diagnostic of the engine; the error text of the parser does not forward that message, so
	/// the line that stopped the extraction stays out of it.
	/// </summary>
	[Fact]
	public void TryParse_BundledTemplateThatAbortsOnASecret_IsFailedWithoutTheSecret()
	{
		// Arrange
		string output = BundleSamples.SHOW_IP_INTERFACE + "TotallyUnexpected " + ParsingTemplates.SECRET + "\n";

		// Act
		ParseOutcome outcome = conformance.Parser.TryParse(BundleSamples.PLATFORM, BundleSamples.INTERFACE_COMMAND, output, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.Empty(outcome.Records);
		Assert.NotNull(outcome.Error);
		Assert.Contains(DiagnosticCodes.TX1001, outcome.Error, StringComparison.Ordinal);
		Assert.Contains("cisco_ios_show_ip_interface", outcome.Error, StringComparison.Ordinal);
		Assert.DoesNotContain(ParsingTemplates.SECRET, outcome.Error, StringComparison.Ordinal);
		Assert.DoesNotContain("TotallyUnexpected", outcome.Error, StringComparison.Ordinal);
	}

	/// <summary>The template of the Cisco pack that is run by name behaves the same: the failure does not quote the output.</summary>
	[Fact]
	public void TryParse_BundledTemplateByNameThatAbortsOnASecret_IsFailedWithoutTheSecret()
	{
		// Arrange
		string output = BundleSamples.SHOW_IP_INTERFACE + "TotallyUnexpected " + ParsingTemplates.SECRET + "\n";

		// Act
		ParseOutcome outcome = conformance.Parser.TryParse("ignored", "ignored", output, templateName: "cisco_ios_show_ip_interface", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.NotNull(outcome.Error);
		Assert.DoesNotContain(ParsingTemplates.SECRET, outcome.Error, StringComparison.Ordinal);
	}

	/// <summary>A parse that finds no template does not quote the output either, nor the platform and the command that were asked for.</summary>
	[Fact]
	public void TryParse_NoTemplate_DoesNotQuoteTheOutputThePlatformOrTheCommand()
	{
		// Arrange
		string platform = "platform-" + ParsingTemplates.SECRET;
		string command = "command-" + ParsingTemplates.SECRET;

		// Act
		ParseOutcome outcome = conformance.Parser.TryParse(platform, command, "output " + ParsingTemplates.SECRET, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.NotNull(outcome.Error);
		Assert.DoesNotContain(ParsingTemplates.SECRET, outcome.Error, StringComparison.Ordinal);
	}

	/// <summary>The error text of a template problem is made of a code and a position: for a template with errors it names the line and the column.</summary>
	[Fact]
	public void TryParse_TemplateWithErrors_NamesTheCodeAndThePositionOfTheProblem()
	{
		// Arrange & Act
		ParseOutcome outcome = InMemoryTemplates.Parser().TryParse(ParsingTemplates.PLATFORM, "show broken", "x\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.NotNull(outcome.Error);
		Assert.Matches(@"TX0003\s\w+ at \d+:\d+", outcome.Error);
	}
}
