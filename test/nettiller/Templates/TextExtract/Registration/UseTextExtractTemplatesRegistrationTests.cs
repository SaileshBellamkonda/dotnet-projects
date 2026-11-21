// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Providers;

using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

/// <summary>
/// Tests of the services that <c>UseTextExtractTemplates</c> registers: the template provider and the parser of the container, both unkeyed singletons added with <c>TryAdd</c>, so that a registration the host made before is kept, a later call replaces the sources of an earlier one, <c>UseOutputParser</c> replaces the parser, and no structured parser is registered.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class UseTextExtractTemplatesRegistrationTests
{
	private static ServiceDescriptor[] DescriptorsOf<T>(ServiceCollection services) => [.. services.Where(static descriptor => descriptor.ServiceType == typeof(T))];

	#region What is registered

	/// <summary>The template provider is registered once, as an unkeyed singleton.</summary>
	[Fact]
	public void UseTextExtractTemplates_Default_RegistersTheTemplateProviderAsAnUnkeyedSingleton()
	{
		// Arrange
		ServiceCollection services = [];

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });

		// Assert
		ServiceDescriptor descriptor = Assert.Single(DescriptorsOf<ITextExtractTemplateProvider>(services));
		Assert.Equal(ServiceLifetime.Singleton, descriptor.Lifetime);
		Assert.False(descriptor.IsKeyedService);
	}

	/// <summary>The CLI output parser is registered once, as an unkeyed singleton.</summary>
	[Fact]
	public void UseTextExtractTemplates_Default_RegistersTheOutputParserAsAnUnkeyedSingleton()
	{
		// Arrange
		ServiceCollection services = [];

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });

		// Assert
		ServiceDescriptor descriptor = Assert.Single(DescriptorsOf<ICliOutputParser>(services));
		Assert.Equal(ServiceLifetime.Singleton, descriptor.Lifetime);
		Assert.False(descriptor.IsKeyedService);
	}

	/// <summary>The registered parser is the router of NetTiller.Core, which is the parser of every template engine of the container, and the container hands out one instance.</summary>
	[Fact]
	public void UseTextExtractTemplates_Default_ResolvesOneParserThatIsTheRouterOfTheCore()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ICliOutputParser first = provider.GetRequiredService<ICliOutputParser>();
		ICliOutputParser second = provider.GetRequiredService<ICliOutputParser>();

		// Assert
		Assert.Equal("TemplateEngineRouter", first.GetType().Name);
		Assert.Same(first, second);
	}

	/// <summary>With no source the registered provider holds nothing, and the container hands out one instance.</summary>
	[Fact]
	public void UseTextExtractTemplates_Default_ResolvesOneProviderThatHoldsNothing()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ITextExtractTemplateProvider first = provider.GetRequiredService<ITextExtractTemplateProvider>();
		ITextExtractTemplateProvider second = provider.GetRequiredService<ITextExtractTemplateProvider>();

		// Assert
		Assert.True(HoldsNothing(first));
		Assert.Same(first, second);
	}

	/// <summary>The registered parser parses device output with the templates of the pack of the Arista package that the callback adds.</summary>
	[Fact]
	public void UseTextExtractTemplates_WithTheAristaPack_ParsesWithTheTemplatesOfThePackage()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static templates => templates.AddAristaTemplates());
		using ServiceProvider provider = services.BuildServiceProvider();
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse(ARISTA_PLATFORM, ARISTA_HOSTNAME_COMMAND, ARISTA_HOSTNAME_OUTPUT, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(["spine1"], outcome.Records.Select(static record => record.Values["hostname"]));
		Assert.Equal(["spine1.company.com"], outcome.Records.Select(static record => record.Values["fqdn"]));
	}

	/// <summary>The engine holds no template of its own: the registered parser has none for a Cisco platform until the callback adds the pack of the Cisco package, and then parses with the templates of the package.</summary>
	[Fact]
	public void UseTextExtractTemplates_WithTheCiscoPack_ParsesWithTheTemplatesOfThePackage()
	{
		// Arrange
		ServiceCollection withoutPack = [];
		_ = withoutPack.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		ServiceCollection withPack = [];
		_ = withPack.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static templates => templates.AddCiscoTemplates());
		using ServiceProvider bare = withoutPack.BuildServiceProvider();
		using ServiceProvider provider = withPack.BuildServiceProvider();

		// Act
		ParseOutcome none = bare.GetRequiredService<ICliOutputParser>().TryParse(CISCO_PLATFORM, CISCO_MODULE_COMMAND, ModuleOutput(), cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome outcome = provider.GetRequiredService<ICliOutputParser>().TryParse(CISCO_PLATFORM, CISCO_MODULE_COMMAND, ModuleOutput(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, none.Status);
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(["1", "2"], outcome.Records.Select(static record => record.Values["module"]));
	}

	/// <summary>No structured output parser is registered: NetTiller adapts the CLI output parser into its chain by itself.</summary>
	[Fact]
	public void UseTextExtractTemplates_Default_RegistersNoStructuredOutputParser()
	{
		// Arrange
		ServiceCollection services = [];

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Empty(DescriptorsOf<IStructuredOutputParser>(services));
		Assert.Empty(provider.GetServices<IStructuredOutputParser>());
	}

	/// <summary>The chain of NetTiller holds exactly one parser, the adapter of the CLI output parser.</summary>
	[Fact]
	public void UseTextExtractTemplates_Default_PutsOnlyTheCliAdapterIntoTheChain()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		StructuredOutputParserChain chain = provider.GetRequiredService<StructuredOutputParserChain>();

		// Assert
		Assert.Equal(["cli-output-parser"], chain.Parsers.Select(static parser => parser.Name));
	}

	#endregion

	#region Repeating the call and registrations of the host

	/// <summary>A second call adds no second registration: each service keeps one registration, and the engine is the one the last call registered.</summary>
	[Fact]
	public void UseTextExtractTemplates_CalledTwice_KeepsOneRegistrationOfEachService()
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		// Act
		_ = builder.UseTextExtractTemplates(static _ => { }).UseTextExtractTemplates(static _ => { });

		// Assert
		_ = Assert.Single(DescriptorsOf<ITextExtractTemplateProvider>(services));
		_ = Assert.Single(DescriptorsOf<ICliOutputParser>(services));
	}

	/// <summary>A second call replaces the first as a whole, its options included: the providers of the last call are the ones in use.</summary>
	[Fact]
	public void UseTextExtractTemplates_CalledTwice_UsesTheOptionsOfTheLastCall()
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		EmptyTemplateProvider first = new();
		EmptyTemplateProvider second = new();

		// Act
		_ = builder
			.UseTextExtractTemplates(static _ => { }, options => options.Providers.Add(first))
			.UseTextExtractTemplates(static _ => { }, options => options.Providers.Add(second));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Same(second, provider.GetRequiredService<ITextExtractTemplateProvider>());
	}

	/// <summary>The options of a second call are validated before anything is replaced: an invalid second call throws.</summary>
	[Fact]
	public void UseTextExtractTemplates_SecondCallWithInvalidOptions_StillThrows()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });

		// Act & Assert
		_ = Assert.Throws<InvalidOperationException>(() => builder.UseTextExtractTemplates(static _ => { }, static options => options.MatchTimeout = TimeSpan.Zero));
	}

	/// <summary>A second call whose directory does not exist replaces the first: the missing directory is reported when the provider is resolved, as for a first call.</summary>
	[Fact]
	public void UseTextExtractTemplates_SecondCallWithAMissingDirectory_ReplacesTheFirstAndFailsAtResolution()
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		_ = builder.UseTextExtractTemplates(static _ => { }, static options => options.TemplateDirectory = "a-directory-that-does-not-exist");
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act & Assert
		_ = Assert.Throws<DirectoryNotFoundException>(() => provider.GetRequiredService<ITextExtractTemplateProvider>());
	}

	/// <summary>A parser registered before the call is kept: it stays the parser of the host.</summary>
	[Fact]
	public void UseTextExtractTemplates_ParserRegisteredFirst_KeepsThatParser()
	{
		// Arrange
		ServiceCollection services = [];
		ReplacementCliOutputParser mine = new();
		services.AddSingleton<ICliOutputParser>(mine);

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Same(mine, provider.GetRequiredService<ICliOutputParser>());
		_ = Assert.Single(DescriptorsOf<ICliOutputParser>(services));
	}

	/// <summary>A parser registered first does not stop the template provider from being registered, so a consumer can still resolve it.</summary>
	[Fact]
	public void UseTextExtractTemplates_ParserRegisteredFirst_StillRegistersTheTemplateProvider()
	{
		// Arrange
		ServiceCollection services = [];
		services.AddSingleton<ICliOutputParser>(new ReplacementCliOutputParser());

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.True(HoldsNothing(provider.GetRequiredService<ITextExtractTemplateProvider>()));
	}

	/// <summary>A template provider registered before the call is kept, and the parser is built over it.</summary>
	[Fact]
	public void UseTextExtractTemplates_ProviderRegisteredFirst_ParserUsesThatProvider()
	{
		// Arrange
		ServiceCollection services = [];
		RecordingTemplateProvider mine = new("mine", Provider(WIDGET_CATALOG, new Dictionary<string, string> { [WIDGET_TEMPLATE_NAME] = WIDGET_TEMPLATE }));
		services.AddSingleton<ITextExtractTemplateProvider>(mine);
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		using ServiceProvider provider = services.BuildServiceProvider();
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse(WIDGET_PLATFORM, WIDGET_COMMAND, Lf(WIDGET_OUTPUT), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Same(mine, provider.GetRequiredService<ITextExtractTemplateProvider>());
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(1, mine.FindCount);
	}

	#endregion

	#region UseOutputParser replaces the parser

	/// <summary>A parser chosen with <c>UseOutputParser</c> after the call replaces the TextExtract parser.</summary>
	[Fact]
	public void UseOutputParser_AfterUseTextExtractTemplates_ReplacesTheParser()
	{
		// Arrange
		ServiceCollection services = [];

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).UseOutputParser<ReplacementCliOutputParser>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.IsType<ReplacementCliOutputParser>(provider.GetRequiredService<ICliOutputParser>());
		_ = Assert.Single(DescriptorsOf<ICliOutputParser>(services));
	}

	/// <summary>A parser chosen with <c>UseOutputParser</c> before the call stays the parser of the host: the parser of the container is added with <c>TryAdd</c>, so the registration of the host is kept.</summary>
	[Fact]
	public void UseOutputParser_BeforeUseTextExtractTemplates_StaysTheParser()
	{
		// Arrange
		ServiceCollection services = [];

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UseOutputParser<ReplacementCliOutputParser>().UseTextExtractTemplates(static _ => { });
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.IsType<ReplacementCliOutputParser>(provider.GetRequiredService<ICliOutputParser>());
		_ = Assert.Single(DescriptorsOf<ICliOutputParser>(services));
	}

	/// <summary>The template provider stays registered when the parser is replaced, so a consumer can still resolve it.</summary>
	[Fact]
	public void UseOutputParser_AfterUseTextExtractTemplates_KeepsTheTemplateProvider()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).UseOutputParser<ReplacementCliOutputParser>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ITextExtractTemplateProvider resolved = provider.GetRequiredService<ITextExtractTemplateProvider>();

		// Assert
		Assert.True(HoldsNothing(resolved));
	}

	/// <summary>The chain of NetTiller adapts the replacement parser, not the TextExtract parser.</summary>
	[Fact]
	public void UseOutputParser_AfterUseTextExtractTemplates_ChainUsesTheReplacement()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).UseOutputParser<ReplacementCliOutputParser>();
		using ServiceProvider provider = services.BuildServiceProvider();
		StructuredOutputParserChain chain = provider.GetRequiredService<StructuredOutputParserChain>();

		// Act
		StructuredParseOutcome outcome = chain.TryParse(CISCO_PLATFORM, CISCO_MODULE_COMMAND, ModuleOutput(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(StructuredParseStatus.Parsed, outcome.Status);
		Assert.Equal(ReplacementCliOutputParser.SOURCE, outcome.Node![0]!["source"]!.GetValue<string>());
	}

	#endregion
}
