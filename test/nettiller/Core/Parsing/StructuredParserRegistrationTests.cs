// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <c>AddStructuredOutputParser</c> and of how the chain of a credential domain is put together from the registrations of the domain: keyed and unkeyed parsers, and the adapter of the
/// <see cref="ICliOutputParser"/> that the session also uses.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class StructuredParserRegistrationTests
{
	private const string LAB = "lab";

	private static NetTillerBuilder Builder(ServiceCollection services, string? key = null) => new(services, key);

	private static string[] Names(StructuredOutputParserChain chain) => [.. chain.Parsers.Select(static parser => parser.Name)];

	#region AddStructuredOutputParser

	[Fact]
	public void AddStructuredOutputParser_Default_JoinsTheChainOfTheDefaultDomain()
	{
		// Arrange
		ServiceCollection services = [];
		_ = Builder(services).AddStructuredOutputParser<TemplateParser>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		StructuredOutputParserChain chain = StructuredParserServices.CreateChain(provider, null);

		// Assert
		Assert.Equal(["template"], Names(chain));
	}

	[Fact]
	public void AddStructuredOutputParser_Twice_RegistersTheParserOnce()
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = Builder(services);

		// Act
		_ = builder.AddStructuredOutputParser<TemplateParser>().AddStructuredOutputParser<TemplateParser>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["template"], Names(StructuredParserServices.CreateChain(provider, null)));
	}

	[Fact]
	public void AddStructuredOutputParser_Keyed_Twice_RegistersTheParserOnce()
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = Builder(services, LAB);

		// Act
		_ = builder.AddStructuredOutputParser<TemplateParser>().AddStructuredOutputParser<TemplateParser>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["template"], Names(StructuredParserServices.CreateChain(provider, LAB)));
	}

	[Fact]
	public void AddStructuredOutputParser_ReturnsTheBuilder()
	{
		// Arrange
		INetTillerBuilder builder = Builder([]);

		// Act
		INetTillerBuilder returned = builder.AddStructuredOutputParser<TemplateParser>();

		// Assert
		Assert.Same(builder, returned);
	}

	[Fact]
	public void AddStructuredOutputParser_NullBuilder_Throws()
	{
		// Arrange & Act
		ArgumentNullException ex = Assert.Throws<ArgumentNullException>(() => NetTillerStructuredParserBuilderExtensions.AddStructuredOutputParser<TemplateParser>(null!));

		// Assert
		Assert.Equal("builder", ex.ParamName);
	}

	[Fact]
	public void AddStructuredOutputParser_ParserWithADependency_IsCreatedByTheContainerOnce()
	{
		// Arrange
		ServiceCollection services = [];
		services.AddSingleton(new Dependency("catalogue"));
		_ = Builder(services).AddStructuredOutputParser<DependentParser>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		StructuredOutputParserChain first = StructuredParserServices.CreateChain(provider, null);
		StructuredOutputParserChain second = StructuredParserServices.CreateChain(provider, null);

		// Assert
		Assert.Equal(["dependent:catalogue"], Names(first));
		Assert.Same(first.Parsers[0], second.Parsers[0]);
	}

	#endregion

	#region Chain of a domain

	[Fact]
	public void CreateChain_NothingRegistered_IsAnEmptyChainThatAnswersNoParser()
	{
		// Arrange
		using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();

		// Act
		StructuredOutputParserChain chain = StructuredParserServices.CreateChain(provider, null);
		StructuredParseOutcome outcome = chain.TryParse("cisco_ios", "show version", "output", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Empty(chain.Parsers);
		Assert.Equal(StructuredParseReason.NoParser, outcome.Reason);
	}

	[Fact]
	public void CreateChain_ACliParser_JoinsTheChainAsTheLastAdapter()
	{
		// Arrange
		ServiceCollection services = [];
		services.AddSingleton(AllDrivers.Registry);
		_ = Builder(services).AddStructuredOutputParser<TemplateParser>().UseOutputParser<CoveringCliParser>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		StructuredOutputParserChain chain = StructuredParserServices.CreateChain(provider, null);

		// Assert
		Assert.Equal(["template", "cli-output-parser"], Names(chain));
	}

	[Fact]
	public void CreateChain_OnlyACliParser_StillProducesDocuments()
	{
		// Arrange
		ServiceCollection services = [];
		services.AddSingleton(AllDrivers.Registry);
		_ = Builder(services).UseOutputParser<CoveringCliParser>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		StructuredParseOutcome outcome = StructuredParserServices.CreateChain(provider, null).TryParse("cisco_ios", "show version", "version 15.2", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(StructuredParseStatus.Parsed, outcome.Status);
		Assert.Equal("15.2", outcome.Node![0]!["version"]!.GetValue<string>());
	}

	[Fact]
	public void CreateChain_AParserForACommandTheCliParserAlsoKnows_IsAskedFirst()
	{
		// Arrange
		ServiceCollection services = [];
		services.AddSingleton(AllDrivers.Registry);
		_ = Builder(services).AddStructuredOutputParser<TemplateParser>().UseOutputParser<CoveringCliParser>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		StructuredParseOutcome outcome = StructuredParserServices.CreateChain(provider, null).TryParse("cisco_ios", "show version", "version 15.2", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("template", outcome.Node!["parser"]!.GetValue<string>());
	}

	[Fact]
	public void CreateChain_KeyedDomain_HoldsItsOwnParsersAndTheDefaultOnes()
	{
		// Arrange
		ServiceCollection services = [];
		_ = Builder(services).AddStructuredOutputParser<TemplateParser>();
		_ = Builder(services, LAB).AddStructuredOutputParser<LabParser>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		StructuredOutputParserChain lab = StructuredParserServices.CreateChain(provider, LAB);
		StructuredOutputParserChain other = StructuredParserServices.CreateChain(provider, null);

		// Assert
		Assert.Equal(["lab", "template"], Names(lab));
		Assert.Equal(["template"], Names(other));
	}

	[Fact]
	public void CreateChain_KeyedDomain_UsesItsOwnCliParserAndFallsBackToTheDefaultOne()
	{
		// Arrange
		ServiceCollection services = [];
		services.AddSingleton(AllDrivers.Registry);
		_ = Builder(services).UseOutputParser<CoveringCliParser>();
		_ = Builder(services, LAB).UseOutputParser<LabCliParser>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		StructuredParseOutcome lab = StructuredParserServices.CreateChain(provider, LAB).TryParse("cisco_ios", "show version", "version 15.2", cancellationToken: TestContext.Current.CancellationToken);
		StructuredParseOutcome fallback = StructuredParserServices.CreateChain(provider, "other").TryParse("cisco_ios", "show version", "version 15.2", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("lab", lab.Node![0]!["from"]!.GetValue<string>());
		Assert.Equal("15.2", fallback.Node![0]!["version"]!.GetValue<string>());
	}

	[Fact]
	public void CreateChain_RegisteredLimits_BoundTheChain()
	{
		// Arrange
		ServiceCollection services = [];
		services.AddSingleton(new StructuredParseLimits { MaxInputLength = 4 });
		_ = Builder(services).AddStructuredOutputParser<TemplateParser>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		StructuredParseOutcome outcome = StructuredParserServices.CreateChain(provider, null).TryParse("p", "c", "longer than four", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(StructuredParseReason.InputTooLarge, outcome.Reason);
	}

	#endregion

	private sealed record Dependency(string Name);

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container.")]
	private sealed class TemplateParser : IStructuredOutputParser
	{
		public string Name => "template";

		public int Priority => StructuredParserPriorities.TEMPLATE;

		public StructuredParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default) =>
			StructuredParseOutcome.Parsed(new JsonObject { ["parser"] = "template" });
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container.")]
	private sealed class LabParser : IStructuredOutputParser
	{
		public string Name => "lab";

		public int Priority => StructuredParserPriorities.COMMAND_PARSER;

		public StructuredParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default) =>
			StructuredParseOutcome.NotFound();
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container.")]
	private sealed class DependentParser(Dependency dependency) : IStructuredOutputParser
	{
		public string Name => "dependent:" + dependency.Name;

		public int Priority => StructuredParserPriorities.TEMPLATE;

		public StructuredParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default) =>
			StructuredParseOutcome.NotFound();
	}

	private class CoveringCliParser : ICliOutputParser
	{
		public virtual ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default) =>
			new(ParseStatus.Parsed, [new ParsedRecord(new Dictionary<string, string> { ["version"] = rawOutput.Length > 8 ? rawOutput[8..] : rawOutput }, new Dictionary<string, IReadOnlyList<string>>())]);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container.")]
	private sealed class LabCliParser : CoveringCliParser
	{
		public override ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default) =>
			new(ParseStatus.Parsed, [new ParsedRecord(new Dictionary<string, string> { ["from"] = "lab" }, new Dictionary<string, IReadOnlyList<string>>())]);
	}
}
