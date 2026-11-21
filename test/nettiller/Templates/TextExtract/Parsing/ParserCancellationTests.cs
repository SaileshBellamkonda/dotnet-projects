// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Parsing;

/// <summary>
/// Tests of the token of <see cref="TextExtractCliOutputParser"/>: it reaches the engine, a cancellation is thrown and never turned into a failed outcome, and the time limit of the structured chain stops an extraction.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ParserCancellationTests
{
	/// <summary>A cancelled token stops the engine, for a template that is looked up and for one that is named, and no outcome comes back.</summary>
	/// <param name="templateName">The template name, or <see langword="null"/> to look one up.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(ParsingTemplates.INTERFACES)]
	public void TryParse_CancelledToken_ThrowsTheCancellationOfTheEngine(string? templateName)
	{
		// Arrange
		using CancellationTokenSource caller = new();
		caller.Cancel();
		TextExtractCliOutputParser parser = InMemoryTemplates.Parser();

		// Act
		OperationCanceledException exception = Assert.Throws<OperationCanceledException>(
			() => parser.TryParse(ParsingTemplates.PLATFORM, "show interfaces", ParsingTemplates.INTERFACES_OUTPUT, templateName: templateName, cancellationToken: caller.Token));

		// Assert
		Assert.Equal(caller.Token, exception.CancellationToken);
	}

	/// <summary>The time limit of the structured chain reaches the engine: the limit runs out after the template is found, and the extraction of a long output stops, so the chain reports the limit.</summary>
	[Fact]
	public void TheChain_WhenItsTimeLimitRunsOut_StopsTheExtractionAndReportsTheLimit()
	{
		// Arrange
		ManualTimeProvider time = new();
		ServiceCollection services = [];
		_ = services.AddSingleton<TimeProvider>(time);
		_ = services.AddSingleton(new StructuredParseLimits { Timeout = TimeSpan.FromSeconds(1) });
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(
			static _ => { },
			options => options.Providers.Add(new TimeElapsingProvider(InMemoryTemplates.Provider(), () => time.Advance(TimeSpan.FromSeconds(2)))));
		using ServiceProvider provider = services.BuildServiceProvider();
		StructuredOutputParserChain chain = provider.GetRequiredService<StructuredOutputParserChain>();
		string longOutput = string.Concat(Enumerable.Repeat(ParsingTemplates.INTERFACES_OUTPUT, 2_000));

		// Act
		StructuredParseOutcome outcome = chain.TryParse(ParsingTemplates.PLATFORM, "show interfaces", longOutput, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(StructuredParseStatus.Failed, outcome.Status);
		Assert.Equal(StructuredParseReason.TimedOut, outcome.Reason);
	}

	// The time passes while the template is looked up, so the time limit has run out when the engine starts on the output.
	private sealed class TimeElapsingProvider(ITextExtractTemplateProvider inner, Action elapse) : ITextExtractTemplateProvider
	{
		public LibraryLookup? Find(string platform, string command)
		{
			LibraryLookup? lookup = inner.Find(platform, command);
			elapse();
			return lookup;
		}

		public TemplateParseResult GetTemplate(string name) => inner.GetTemplate(name);
	}
}
