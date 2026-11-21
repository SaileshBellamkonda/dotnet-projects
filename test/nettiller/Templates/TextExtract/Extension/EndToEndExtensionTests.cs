// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Providers;

using static GoldBull.NetTiller.Templates.TextExtract.Extension.ConsumerCollections;
using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;

namespace GoldBull.NetTiller.Templates.TextExtract.Extension;

/// <summary>
/// End-to-end tests of a consumer: <c>AddNetTiller().UseTextExtractTemplates(static templates => templates.AddCiscoIosTemplates(), ...)</c>, the parser resolved from the container turning text into records with a consumer template, and the structured chain turning the same text into a document.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EndToEndExtensionTests : IDisposable
{
	private readonly TemporaryTemplateDirectory _directory = new();

	/// <summary>Deletes the temporary directory.</summary>
	public void Dispose() => _directory.Dispose();

	private ServiceProvider HostWithWidgets()
	{
		string path = _directory.WriteCollection(WIDGET_CATALOG, new Dictionary<string, string> { [WIDGET_TEMPLATE_NAME] = WIDGET_TEMPLATE });
		return Host(options => options.TemplateDirectory = path);
	}

	/// <summary>The parser turns the text into one record per row: scalar fields as values, list fields as lists, and every key in lower case.</summary>
	[Fact]
	public void TryParse_ConsumerTemplate_ReturnsRecordsWithLowerCaseKeys()
	{
		// Arrange
		using ServiceProvider host = HostWithWidgets();
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse(WIDGET_PLATFORM, WIDGET_COMMAND, Lf(WIDGET_OUTPUT), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Null(outcome.Error);
		Assert.Equal(2, outcome.Records.Count);
		ParsedRecord first = outcome.Records[0];
		Assert.Equal("alpha", first.Values["name"]);
		Assert.Equal("3", first.Values["size"]);
		Assert.Equal(["red", "blue"], first.ListValues["tags"]);
		Assert.Equal(["name", "size"], first.Values.Keys.Order(StringComparer.Ordinal));
		Assert.Equal(["tags"], first.ListValues.Keys);
		ParsedRecord second = outcome.Records[1];
		Assert.Equal("beta", second.Values["name"]);
		Assert.Equal("7", second.Values["size"]);
		Assert.Equal(["green"], second.ListValues["tags"]);
	}

	/// <summary>The command is matched from its start, so a command with arguments finds the consumer entry.</summary>
	[Fact]
	public void TryParse_CommandWithArguments_FindsTheConsumerEntry()
	{
		// Arrange
		using ServiceProvider host = HostWithWidgets();
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse(WIDGET_PLATFORM, WIDGET_COMMAND + " brief", Lf(WIDGET_OUTPUT), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(2, outcome.Records.Count);
	}

	/// <summary>The structured chain of the container presents the same records as a JSON array of objects: strings for values and arrays for lists.</summary>
	[Fact]
	public void TryParse_ChainWithAConsumerTemplate_ReturnsADocument()
	{
		// Arrange
		using ServiceProvider host = HostWithWidgets();
		StructuredOutputParserChain chain = host.GetRequiredService<StructuredOutputParserChain>();

		// Act
		StructuredParseOutcome outcome = chain.TryParse(WIDGET_PLATFORM, WIDGET_COMMAND, Lf(WIDGET_OUTPUT), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(StructuredParseStatus.Parsed, outcome.Status);
		JsonArray rows = Assert.IsType<JsonArray>(outcome.Node);
		Assert.Equal(2, rows.Count);
		JsonObject first = Assert.IsType<JsonObject>(rows[0]);
		Assert.Equal("alpha", first["name"]!.GetValue<string>());
		Assert.Equal("3", first["size"]!.GetValue<string>());
		Assert.Equal(["red", "blue"], first["tags"]!.AsArray().Select(static item => item!.GetValue<string>()));
		JsonObject second = Assert.IsType<JsonObject>(rows[1]);
		Assert.Equal("beta", second["name"]!.GetValue<string>());
		Assert.Equal(["green"], second["tags"]!.AsArray().Select(static item => item!.GetValue<string>()));
	}

	/// <summary>The chain asks the consumer templates by name when the caller names one.</summary>
	[Fact]
	public void TryParse_ChainWithATemplateName_UsesThatTemplate()
	{
		// Arrange
		using ServiceProvider host = HostWithWidgets();
		StructuredOutputParserChain chain = host.GetRequiredService<StructuredOutputParserChain>();

		// Act
		StructuredParseOutcome outcome = chain.TryParse("any_platform", "any command", Lf(WIDGET_OUTPUT), templateName: WIDGET_TEMPLATE_NAME, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(StructuredParseStatus.Parsed, outcome.Status);
		Assert.Equal(2, outcome.Node!.AsArray().Count);
	}

	/// <summary>A command that no source covers is reported by the chain as not found.</summary>
	[Fact]
	public void TryParse_ChainWithAnUnknownCommand_ReportsNotFound()
	{
		// Arrange
		using ServiceProvider host = HostWithWidgets();
		StructuredOutputParserChain chain = host.GetRequiredService<StructuredOutputParserChain>();

		// Act
		StructuredParseOutcome outcome = chain.TryParse(WIDGET_PLATFORM, "show nothing of the kind", "anything", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(StructuredParseStatus.NotFound, outcome.Status);
		Assert.Null(outcome.Node);
	}

	/// <summary>Output that the consumer template does not match gives no record, which the chain reports as a failure and not as a document.</summary>
	[Fact]
	public void TryParse_ChainWithOutputThatMatchesNoRule_ReportsFailed()
	{
		// Arrange
		using ServiceProvider host = HostWithWidgets();
		StructuredOutputParserChain chain = host.GetRequiredService<StructuredOutputParserChain>();

		// Act
		StructuredParseOutcome outcome = chain.TryParse(WIDGET_PLATFORM, WIDGET_COMMAND, "nothing that the template knows\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(StructuredParseStatus.Failed, outcome.Status);
		Assert.Null(outcome.Node);
	}

	/// <summary>NetTiller asks the <c>cisco_ios</c> templates after <c>cisco_xe</c>: a consumer override of a <c>cisco_ios</c> command answers for <c>cisco_xe</c> as well.</summary>
	[Fact]
	public void TryParse_ChainWithTheCiscoXePlatform_RetriesWithTheCiscoIosOverride()
	{
		// Arrange
		string path = _directory.WriteCollection(MODULE_CATALOG, ModuleTemplates());
		using ServiceProvider host = Host(options => options.TemplateDirectory = path);
		StructuredOutputParserChain chain = host.GetRequiredService<StructuredOutputParserChain>();

		// Act
		StructuredParseOutcome outcome = chain.TryParse("cisco_xe", CISCO_MODULE_COMMAND, ModuleOutput(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(StructuredParseStatus.Parsed, outcome.Status);
		JsonArray rows = Assert.IsType<JsonArray>(outcome.Node);
		Assert.Equal(["1", "2"], rows.Select(static row => row!["slot"]!.GetValue<string>()));
	}

	/// <summary>The same retry reaches the <c>cisco_ios</c> templates of the Cisco pack when the consumer adds nothing for the command.</summary>
	[Fact]
	public void TryParse_ChainWithTheCiscoXePlatform_RetriesWithTheCiscoIosTemplateOfThePack()
	{
		// Arrange
		using ServiceProvider host = Host(null);
		StructuredOutputParserChain chain = host.GetRequiredService<StructuredOutputParserChain>();

		// Act
		StructuredParseOutcome outcome = chain.TryParse("cisco_xe", CISCO_POWER_COMMAND, PowerOutput(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(StructuredParseStatus.Parsed, outcome.Status);
		Assert.Equal(["PS1", "PS2"], outcome.Node!.AsArray().Select(static row => row!["ps"]!.GetValue<string>()));
	}

	/// <summary>The parser does not retry: asked for <c>cisco_xe</c> directly it finds no entry, and the callers that ask the platforms of a device type one after the other do the retry.</summary>
	[Fact]
	public void TryParse_ParserWithTheCiscoXePlatform_DoesNotRetry()
	{
		// Arrange
		using ServiceProvider host = Host(null);
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse("cisco_xe", CISCO_POWER_COMMAND, PowerOutput(), cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome ios = parser.TryParse("cisco_ios", CISCO_POWER_COMMAND, PowerOutput(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(ParseStatus.Parsed, ios.Status);
		Assert.Equal(2, ios.Records.Count);
	}

	/// <summary>A consumer that adds its templates from a provider of the list gets the same document through the chain.</summary>
	[Fact]
	public void TryParse_ChainWithAProviderOfTheList_ReturnsADocument()
	{
		// Arrange
		LibraryTemplateProvider widgets = Provider(WIDGET_CATALOG, new Dictionary<string, string> { [WIDGET_TEMPLATE_NAME] = WIDGET_TEMPLATE });
		using ServiceProvider host = Host(options => options.Providers.Add(widgets));
		StructuredOutputParserChain chain = host.GetRequiredService<StructuredOutputParserChain>();

		// Act
		StructuredParseOutcome outcome = chain.TryParse(WIDGET_PLATFORM, WIDGET_COMMAND, Lf(WIDGET_OUTPUT), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(StructuredParseStatus.Parsed, outcome.Status);
		Assert.Equal(["alpha", "beta"], outcome.Node!.AsArray().Select(static row => row!["name"]!.GetValue<string>()));
	}

	/// <summary>The parser is shared by every caller of the container: many threads parse with the consumer template at the same moment and all get the same records.</summary>
	[Fact]
	public void TryParse_ManyThreads_AllGetTheSameRecords()
	{
		// Arrange
		using ServiceProvider host = HostWithWidgets();
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();
		string output = Lf(WIDGET_OUTPUT);

		// Act
		ParseOutcome[] outcomes = ConcurrentRunner.Run(16, _ => parser.TryParse(WIDGET_PLATFORM, WIDGET_COMMAND, output));

		// Assert
		Assert.All(outcomes, static outcome =>
		{
			Assert.Equal(ParseStatus.Parsed, outcome.Status);
			Assert.Equal(["alpha", "beta"], outcome.Records.Select(static record => record.Values["name"]));
		});
	}
}
