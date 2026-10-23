// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the order of the structured parsers when they come from different packages: registered with <c>AddStructuredOutputParser</c> on the default and on a keyed credential domain, resolved as the chain a consumer gets from the
/// container. They pin the rules a parser pack author relies on: the lowest priority is asked first, equal priorities are asked in the order the parsers were added, a parser registered for the key of a domain is
/// asked before an unkeyed parser of the same priority whatever the order of registration, and the adapter of the CLI parser is asked after a parser of its own priority.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StructuredParserOrderTests
{
	private const string LAB = "lab";

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container.")]
	private sealed class FirstCommandParser : NamedParser
	{
		public FirstCommandParser()
			: base("command-first", StructuredParserPriorities.COMMAND_PARSER)
		{
		}
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container.")]
	private sealed class SecondCommandParser : NamedParser
	{
		public SecondCommandParser()
			: base("command-second", StructuredParserPriorities.COMMAND_PARSER)
		{
		}
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container.")]
	private sealed class TemplateOnlyParser : NamedParser
	{
		public TemplateOnlyParser()
			: base("template", StructuredParserPriorities.TEMPLATE)
		{
		}
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container.")]
	private sealed class LateParser : NamedParser
	{
		public LateParser()
			: base("late", StructuredParserPriorities.CLI_ADAPTER)
		{
		}
	}

	private abstract class NamedParser(string name, int priority) : IStructuredOutputParser
	{
		public string Name => name;

		public int Priority => priority;

		public StructuredParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default) =>
			StructuredParseOutcome.Parsed(new JsonObject { ["parser"] = name });
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container.")]
	private sealed class UncoveringCliParser : ICliOutputParser
	{
		public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default) =>
			new(ParseStatus.TemplateNotFound, []);
	}

	private static string[] Names(StructuredOutputParserChain chain) => [.. chain.Parsers.Select(static parser => parser.Name)];

	private static ServiceProvider Build(ServiceCollection services) => services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });

	private static void Configure(NetTillerOptions options) => options.Username = "netops";

	#region Parsers of one domain

	/// <summary>
	/// Verifies that two parsers with the same priority are asked in the order they were added, and that the first one asked decides the document.
	/// </summary>
	/// <param name="firstParserFirst"><see langword="true"/> to add the first parser first.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Chain_TwoParsersWithEqualPriority_AreAskedInTheOrderTheyWereAdded(bool firstParserFirst)
	{
		// Arrange
		string[] expected = firstParserFirst ? ["command-first", "command-second"] : ["command-second", "command-first"];
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(Configure);
		_ = firstParserFirst ? builder.AddStructuredOutputParser<FirstCommandParser>().AddStructuredOutputParser<SecondCommandParser>() : builder.AddStructuredOutputParser<SecondCommandParser>().AddStructuredOutputParser<FirstCommandParser>();
		using ServiceProvider provider = Build(services);

		// Act
		StructuredOutputParserChain chain = provider.GetRequiredService<StructuredOutputParserChain>();
		StructuredParseOutcome outcome = chain.TryParse("cisco_ios", "show version", "output", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(expected, Names(chain));
		Assert.Equal(expected[0], outcome.Node!["parser"]!.GetValue<string>());
	}

	/// <summary>
	/// Verifies that two parsers with different priorities are asked lowest value first, whatever the order they were added in.
	/// </summary>
	/// <param name="templateParserFirst"><see langword="true"/> to add the template parser first.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Chain_TwoParsersWithDifferentPriority_AreAskedLowestValueFirstWhateverTheOrder(bool templateParserFirst)
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(Configure);
		_ = templateParserFirst ? builder.AddStructuredOutputParser<TemplateOnlyParser>().AddStructuredOutputParser<FirstCommandParser>() : builder.AddStructuredOutputParser<FirstCommandParser>().AddStructuredOutputParser<TemplateOnlyParser>();
		using ServiceProvider provider = Build(services);

		// Act
		StructuredOutputParserChain chain = provider.GetRequiredService<StructuredOutputParserChain>();

		// Assert
		Assert.Equal(["command-first", "template"], Names(chain));
	}

	/// <summary>
	/// Verifies that a parser between two others of equal priority keeps the equal ones in the order they were added and sorts the other by its priority.
	/// </summary>
	[Fact]
	public void Chain_ThreeParsers_KeepEqualPrioritiesInTheOrderAddedAroundAHigherOne()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers(Configure).AddStructuredOutputParser<FirstCommandParser>().AddStructuredOutputParser<TemplateOnlyParser>().AddStructuredOutputParser<SecondCommandParser>();
		using ServiceProvider provider = Build(services);

		// Act
		StructuredOutputParserChain chain = provider.GetRequiredService<StructuredOutputParserChain>();

		// Assert
		Assert.Equal(["command-first", "command-second", "template"], Names(chain));
	}

	/// <summary>
	/// Verifies that a parser at the priority of the CLI adapter is asked before the adapter, because the chain adds the adapter after every registered parser.
	/// </summary>
	[Fact]
	public void Chain_AParserAtThePriorityOfTheCliAdapter_IsAskedBeforeTheAdapter()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers(Configure).AddStructuredOutputParser<LateParser>().UseOutputParser<UncoveringCliParser>();
		using ServiceProvider provider = Build(services);

		// Act
		StructuredOutputParserChain chain = provider.GetRequiredService<StructuredOutputParserChain>();

		// Assert
		Assert.Equal(["late", "cli-output-parser"], Names(chain));
	}

	#endregion

	#region Keyed and unkeyed

	/// <summary>
	/// Verifies that a parser added to a keyed domain is asked before an unkeyed parser of the same priority, whatever the order of registration, and that the default domain does not see it.
	/// </summary>
	/// <param name="keyedDomainFirst"><see langword="true"/> to register the keyed domain before the default one.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Chain_AKeyedParserAndAnUnkeyedOneOfEqualPriority_AsksTheKeyedOneFirstWhateverTheOrder(bool keyedDomainFirst)
	{
		// Arrange
		ServiceCollection services = [];
		if (keyedDomainFirst)
		{
			_ = services.AddNetTillerWithDefaultDrivers(Configure, LAB).AddStructuredOutputParser<SecondCommandParser>();
			_ = services.AddNetTiller(Configure).AddStructuredOutputParser<FirstCommandParser>();
		}
		else
		{
			_ = services.AddNetTillerWithDefaultDrivers(Configure).AddStructuredOutputParser<FirstCommandParser>();
			_ = services.AddNetTiller(Configure, LAB).AddStructuredOutputParser<SecondCommandParser>();
		}

		using ServiceProvider provider = Build(services);

		// Act
		StructuredOutputParserChain lab = provider.GetRequiredKeyedService<StructuredOutputParserChain>(LAB);
		StructuredOutputParserChain other = provider.GetRequiredService<StructuredOutputParserChain>();

		// Assert
		Assert.Equal(["command-second", "command-first"], Names(lab));
		Assert.Equal(["command-first"], Names(other));
	}

	/// <summary>
	/// Verifies that a keyed parser of a higher priority value is still asked after an unkeyed parser of a lower one: priority decides first, the key only breaks ties.
	/// </summary>
	[Fact]
	public void Chain_AKeyedParserOfAHigherPriorityValue_IsAskedAfterTheUnkeyedOne()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers(Configure).AddStructuredOutputParser<FirstCommandParser>();
		_ = services.AddNetTiller(Configure, LAB).AddStructuredOutputParser<TemplateOnlyParser>();
		using ServiceProvider provider = Build(services);

		// Act
		StructuredOutputParserChain lab = provider.GetRequiredKeyedService<StructuredOutputParserChain>(LAB);

		// Assert
		Assert.Equal(["command-first", "template"], Names(lab));
	}

	#endregion

	#region A parser type once

	/// <summary>
	/// Verifies that a parser that is added to the default domain and to a keyed one leaves it in the chain of the keyed domain once: the keyed registration is kept, the unkeyed one of the same type that also
	/// serves that domain is skipped, and the chain of the default domain is not changed.
	/// </summary>
	[Fact]
	public void Chain_AParserAddedToTheDefaultAndToAKeyedDomain_IsHeldOnceInTheKeyedChain()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers(Configure).AddStructuredOutputParser<FirstCommandParser>();
		_ = services.AddNetTiller(Configure, LAB).AddStructuredOutputParser<FirstCommandParser>();
		using ServiceProvider provider = Build(services);
		IStructuredOutputParser keyed = Assert.Single(provider.GetKeyedServices<IStructuredOutputParser>(LAB));

		// Act
		StructuredOutputParserChain lab = provider.GetRequiredKeyedService<StructuredOutputParserChain>(LAB);
		StructuredOutputParserChain other = provider.GetRequiredService<StructuredOutputParserChain>();

		// Assert
		Assert.Equal(["command-first"], Names(lab));
		Assert.Same(keyed, Assert.Single(lab.Parsers));
		Assert.Equal(["command-first"], Names(other));
	}

	/// <summary>
	/// Verifies that the parsers of other types are not touched by the rule: the keyed chain of a parser that is in both domains still holds the parser that is in one, and the CLI adapter, in the order of their
	/// priorities.
	/// </summary>
	[Fact]
	public void Chain_ARepeatedParserType_DoesNotHideTheParsersOfOtherTypes()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers(Configure).AddStructuredOutputParser<FirstCommandParser>().AddStructuredOutputParser<TemplateOnlyParser>();
		_ = services.AddNetTiller(Configure, LAB).AddStructuredOutputParser<FirstCommandParser>().AddStructuredOutputParser<SecondCommandParser>().AddStructuredOutputParser<LateParser>().UseOutputParser<UncoveringCliParser>();
		using ServiceProvider provider = Build(services);

		// Act
		StructuredOutputParserChain lab = provider.GetRequiredKeyedService<StructuredOutputParserChain>(LAB);

		// Assert
		Assert.Equal(["command-first", "command-second", "template", "late", "cli-output-parser"], Names(lab));
	}

	/// <summary>
	/// Verifies that two registrations of one parser type without a key, which the host made by instance, leave the first in the chain once.
	/// </summary>
	[Fact]
	public void Chain_TwoUnkeyedInstancesOfOneParserType_HoldsTheFirstOnce()
	{
		// Arrange
		ServiceCollection services = [];
		FirstCommandParser firstInstance = new();
		_ = services.AddNetTillerWithDefaultDrivers(Configure);
		services.AddSingleton<IStructuredOutputParser>(firstInstance);
		services.AddSingleton<IStructuredOutputParser>(new FirstCommandParser());
		using ServiceProvider provider = Build(services);

		// Act
		StructuredOutputParserChain chain = provider.GetRequiredService<StructuredOutputParserChain>();

		// Assert
		Assert.Same(firstInstance, Assert.Single(chain.Parsers));
	}

	#endregion
}
