// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Providers;

using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

/// <summary>
/// Tests of <c>UseTextExtractTemplates</c> on the builder of a keyed credential domain: the parser and the provider are still registered unkeyed, because parsing holds no credentials, and the keyed domain falls back to them.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class KeyedRegistrationTests
{
	private const string LAB = "lab";

	/// <summary>On a keyed builder the services are registered unkeyed: no registration carries a key.</summary>
	[Fact]
	public void UseTextExtractTemplates_KeyedBuilder_RegistersUnkeyedServices()
	{
		// Arrange
		ServiceCollection services = [];

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: LAB).UseTextExtractTemplates(static _ => { });

		// Assert
		ServiceDescriptor parser = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(ICliOutputParser));
		ServiceDescriptor provider = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(ITextExtractTemplateProvider));
		Assert.False(parser.IsKeyedService);
		Assert.False(provider.IsKeyedService);
	}

	/// <summary>The unkeyed parser resolves, and no parser is registered under the key of the domain.</summary>
	[Fact]
	public void UseTextExtractTemplates_KeyedBuilder_ResolvesTheUnkeyedParserOnly()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: LAB).UseTextExtractTemplates(static _ => { });
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ICliOutputParser? unkeyed = provider.GetService<ICliOutputParser>();
		ICliOutputParser? keyed = provider.GetKeyedService<ICliOutputParser>(LAB);

		// Assert
		Assert.Equal("TemplateEngineRouter", unkeyed!.GetType().Name);
		Assert.Null(keyed);
	}

	/// <summary>The chain of the keyed domain falls back to the unkeyed parser and parses with the templates of a vendor pack.</summary>
	[Fact]
	public void UseTextExtractTemplates_KeyedBuilder_ChainOfTheDomainParses()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: LAB).UseTextExtractTemplates(static templates => templates.AddAristaTemplates());
		using ServiceProvider provider = services.BuildServiceProvider();
		StructuredOutputParserChain chain = provider.GetRequiredKeyedService<StructuredOutputParserChain>(LAB);

		// Act
		StructuredParseOutcome outcome = chain.TryParse(ARISTA_PLATFORM, ARISTA_HOSTNAME_COMMAND, ARISTA_HOSTNAME_OUTPUT, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["cli-output-parser"], chain.Parsers.Select(static parser => parser.Name));
		Assert.Equal(StructuredParseStatus.Parsed, outcome.Status);
		_ = Assert.Single(outcome.Node!.AsArray());
	}

	/// <summary>On a keyed builder no structured output parser is registered either.</summary>
	[Fact]
	public void UseTextExtractTemplates_KeyedBuilder_RegistersNoStructuredOutputParser()
	{
		// Arrange
		ServiceCollection services = [];

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: LAB).UseTextExtractTemplates(static _ => { });
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(IStructuredOutputParser));
		Assert.Empty(provider.GetKeyedServices<IStructuredOutputParser>(LAB));
		Assert.Empty(provider.GetServices<IStructuredOutputParser>());
	}

	/// <summary>A keyed domain can choose its own parser with <c>UseOutputParser</c>: the domain uses it and the unkeyed TextExtract parser stays as it is.</summary>
	[Fact]
	public void UseOutputParser_KeyedBuilder_GivesTheDomainItsOwnParser()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: LAB).UseTextExtractTemplates(static _ => { }).UseOutputParser<ReplacementCliOutputParser>();
		using ServiceProvider provider = services.BuildServiceProvider();
		StructuredOutputParserChain chain = provider.GetRequiredKeyedService<StructuredOutputParserChain>(LAB);

		// Act
		StructuredParseOutcome outcome = chain.TryParse(CISCO_PLATFORM, CISCO_MODULE_COMMAND, ModuleOutput(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.IsType<ReplacementCliOutputParser>(provider.GetRequiredKeyedService<ICliOutputParser>(LAB));
		Assert.Equal("TemplateEngineRouter", provider.GetRequiredService<ICliOutputParser>().GetType().Name);
		Assert.Equal(ReplacementCliOutputParser.SOURCE, outcome.Node![0]!["source"]!.GetValue<string>());
	}

	/// <summary>The engine belongs to the whole container: a call from the builder of a keyed domain after one from the default builder replaces the engine, and says so as a problem, because the container has one engine for the format and only the order of the calls would decide.</summary>
	[Fact]
	public void UseTextExtractTemplates_DefaultAndKeyedDomain_TheSecondBuilderReplacesTheEngineAndIsAProblem()
	{
		// Arrange
		ServiceCollection services = [];
		EmptyTemplateProvider first = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }, options => options.Providers.Add(first));

		// Act
		_ = services.AddNetTiller(serviceKey: LAB).UseTextExtractTemplates(static _ => { });
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(ICliOutputParser));
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(TemplateEngineRegistration));
		ITextExtractTemplateProvider resolved = provider.GetRequiredService<ITextExtractTemplateProvider>();
		Assert.NotSame(first, resolved);
		Assert.True(HoldsNothing(resolved));
		FeatureFinding problem = Assert.Single(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
		Assert.Equal(("template-engine", "textextract", LAB), (problem.Seam, problem.Key, problem.Domain));
	}
}
