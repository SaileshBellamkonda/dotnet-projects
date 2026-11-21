// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Parsing;

/// <summary>
/// Tests of the parser inside NetTiller: a host that registers NetTiller with <c>UseTextExtractTemplates</c> gets the structured chain with the adapter of
/// the parser (here with the pack of the IOS templates of the Cisco package), and a <c>cisco_xe</c> platform is parsed with the <c>cisco_ios</c> templates through the chain.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerChainTests
{
	private const string LAB = "lab";

	private static ServiceProvider Build(string? serviceKey = null)
	{
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers(static options => options.Username = "u", serviceKey).UseTextExtractTemplates(static templates => templates.AddCiscoIosTemplates());
		return services.BuildServiceProvider();
	}

	private static StructuredParseOutcome Parse(StructuredOutputParserChain chain, string platform, string command, string output) =>
		chain.TryParse(platform, command, output, cancellationToken: TestContext.Current.CancellationToken);

	/// <summary>The chain of a host holds the adapter of the registered parser and no other parser, because the extension registers no structured parser.</summary>
	[Fact]
	public void Chain_AfterUseTextExtractTemplates_HoldsOnlyTheAdapterOfTheCliParser()
	{
		// Arrange
		using ServiceProvider provider = Build();

		// Act
		StructuredOutputParserChain chain = provider.GetRequiredService<StructuredOutputParserChain>();

		// Assert
		Assert.Equal("TemplateEngineRouter", provider.GetRequiredService<ICliOutputParser>().GetType().Name);
		Assert.Empty(provider.GetServices<IStructuredOutputParser>());
		Assert.Equal(["cli-output-parser"], chain.Parsers.Select(static parser => parser.Name));
	}

	/// <summary>The chain presents the records of the parser as an array of objects: a scalar is a string property and a list an array of strings, under the lower-case keys.</summary>
	[Fact]
	public void Chain_CiscoIosShowVersion_IsAnArrayOfObjectsWithStringsAndArrays()
	{
		// Arrange
		using ServiceProvider provider = Build();
		StructuredOutputParserChain chain = provider.GetRequiredService<StructuredOutputParserChain>();

		// Act
		StructuredParseOutcome outcome = Parse(chain, BundleSamples.PLATFORM, BundleSamples.VERSION_COMMAND, BundleSamples.SHOW_VERSION);

		// Assert
		Assert.Equal(StructuredParseStatus.Parsed, outcome.Status);
		JsonArray rows = Assert.IsType<JsonArray>(outcome.Node);
		JsonObject row = Assert.IsType<JsonObject>(Assert.Single(rows));
		Assert.Equal("15.2(4)E7", row["version"]!.GetValue<string>());
		Assert.Equal(["FOC1234X0AB"], row["serial"]!.AsArray().Select(static item => item!.GetValue<string>()));
	}

	/// <summary>
	/// A <c>cisco_xe</c> platform is parsed with the <c>cisco_ios</c> templates by the retry of NetTiller: the chain gives the same document as for
	/// <c>cisco_ios</c>.
	/// </summary>
	[Fact]
	public void Chain_CiscoXePlatform_IsParsedWithTheCiscoIosTemplatesByTheRetry()
	{
		// Arrange
		using ServiceProvider provider = Build();
		StructuredOutputParserChain chain = provider.GetRequiredService<StructuredOutputParserChain>();
		StructuredParseOutcome expected = Parse(chain, BundleSamples.PLATFORM, BundleSamples.VERSION_COMMAND, BundleSamples.SHOW_VERSION);

		// Act
		StructuredParseOutcome outcome = Parse(chain, "cisco_xe", BundleSamples.VERSION_COMMAND, BundleSamples.SHOW_VERSION);

		// Assert
		Assert.Equal(StructuredParseStatus.Parsed, expected.Status);
		Assert.Equal(StructuredParseStatus.Parsed, outcome.Status);
		Assert.Equal(expected.Node!.ToJsonString(), outcome.Node!.ToJsonString());
	}

	/// <summary>A platform that contains <c>cisco_xe</c> in another form of the name is retried as well, as NetTiller compares the name ignoring case.</summary>
	[Fact]
	public void Chain_CiscoXePlatformInUpperCase_IsRetriedToo()
	{
		// Arrange
		using ServiceProvider provider = Build();
		StructuredOutputParserChain chain = provider.GetRequiredService<StructuredOutputParserChain>();

		// Act
		StructuredParseOutcome outcome = Parse(chain, "CISCO_XE", BundleSamples.VERSION_COMMAND, BundleSamples.SHOW_VERSION);

		// Assert
		Assert.Equal(StructuredParseStatus.Parsed, outcome.Status);
	}

	/// <summary>Called directly, the parser looks the <c>cisco_xe</c> platform up as it is written and does not retry: the platforms a device type falls back to are asked by the callers, one after the other.</summary>
	[Fact]
	public void Parser_CiscoXePlatformCalledDirectly_DoesNotRetry()
	{
		// Arrange
		using ServiceProvider provider = Build();
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome direct = parser.TryParse("cisco_xe", BundleSamples.VERSION_COMMAND, BundleSamples.SHOW_VERSION, cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome ios = parser.TryParse(BundleSamples.PLATFORM, BundleSamples.VERSION_COMMAND, BundleSamples.SHOW_VERSION, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, direct.Status);
		Assert.Equal(ParseStatus.Parsed, ios.Status);
	}

	/// <summary>A platform without templates, with or without the retry, is not found by the chain.</summary>
	[Fact]
	public void Chain_UnknownPlatform_IsNotFound()
	{
		// Arrange
		using ServiceProvider provider = Build();
		StructuredOutputParserChain chain = provider.GetRequiredService<StructuredOutputParserChain>();

		// Act
		StructuredParseOutcome outcome = Parse(chain, "no_such_platform", BundleSamples.VERSION_COMMAND, BundleSamples.SHOW_VERSION);

		// Assert
		Assert.Equal(StructuredParseStatus.NotFound, outcome.Status);
		Assert.Null(outcome.Node);
	}

	/// <summary>An output that a template aborts on is a failure of the chain, and the message of the chain does not hold the output.</summary>
	[Fact]
	public void Chain_OutputThatAbortsTheTemplate_IsFailedWithoutTheOutputInTheMessage()
	{
		// Arrange
		using ServiceProvider provider = Build();
		StructuredOutputParserChain chain = provider.GetRequiredService<StructuredOutputParserChain>();
		string output = BundleSamples.SHOW_IP_INTERFACE + "TotallyUnexpected " + ParsingTemplates.SECRET + "\n";

		// Act
		StructuredParseOutcome outcome = Parse(chain, BundleSamples.PLATFORM, BundleSamples.INTERFACE_COMMAND, output);

		// Assert
		Assert.Equal(StructuredParseStatus.Failed, outcome.Status);
		Assert.Null(outcome.Node);
		Assert.DoesNotContain(ParsingTemplates.SECRET, outcome.Message ?? string.Empty, StringComparison.Ordinal);
	}

	/// <summary>A template named in the call is run as it is, with no retry and no lookup, so the platform of the call is not consulted.</summary>
	[Fact]
	public void Chain_NamedTemplateOnACiscoXePlatform_IsParsedByName()
	{
		// Arrange
		using ServiceProvider provider = Build();
		StructuredOutputParserChain chain = provider.GetRequiredService<StructuredOutputParserChain>();

		// Act
		StructuredParseOutcome outcome = chain.TryParse("cisco_xe", "anything", BundleSamples.SHOW_VERSION, templateName: "cisco_ios_show_version", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(StructuredParseStatus.Parsed, outcome.Status);
	}

	/// <summary>A keyed credential domain falls back to the unkeyed parser that the extension registers, so its chain parses the same commands.</summary>
	[Fact]
	public void Chain_KeyedDomain_UsesTheUnkeyedParserAndTheRetry()
	{
		// Arrange
		using ServiceProvider provider = Build(LAB);
		StructuredOutputParserChain chain = provider.GetRequiredKeyedService<StructuredOutputParserChain>(LAB);

		// Act
		StructuredParseOutcome outcome = Parse(chain, "cisco_xe", BundleSamples.VERSION_COMMAND, BundleSamples.SHOW_VERSION);

		// Assert
		Assert.Equal(StructuredParseStatus.Parsed, outcome.Status);
		Assert.Null(provider.GetKeyedService<ICliOutputParser>(LAB));
		Assert.Equal("TemplateEngineRouter", provider.GetRequiredService<ICliOutputParser>().GetType().Name);
	}

	/// <summary>The output parser of NetTiller replaces the parser of the extension, whichever is registered first, and the chain then asks the replacement.</summary>
	[Fact]
	public void Chain_AfterUseOutputParser_AsksTheReplacement()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers(static options => options.Username = "u").UseTextExtractTemplates(static _ => { }).UseOutputParser<NotFoundCliOutputParser>();
		using ServiceProvider provider = services.BuildServiceProvider();
		StructuredOutputParserChain chain = provider.GetRequiredService<StructuredOutputParserChain>();

		// Act
		StructuredParseOutcome outcome = Parse(chain, BundleSamples.PLATFORM, BundleSamples.VERSION_COMMAND, BundleSamples.SHOW_VERSION);

		// Assert
		Assert.IsType<NotFoundCliOutputParser>(provider.GetRequiredService<ICliOutputParser>());
		Assert.Equal(StructuredParseStatus.NotFound, outcome.Status);
	}
}
