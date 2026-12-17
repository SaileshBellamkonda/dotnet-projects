// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Providers;

using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;
using static GoldBull.NetTiller.Templates.TextExtract.Registration.TemplateProviderHosts;

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

/// <summary>
/// Tests of <c>AddTemplateProvider</c> and the credential domains: a provider added through the default builder is shared by every domain, one added through a keyed builder is composed into that domain only, and a keyed parser
/// exists only for a domain that has a provider of its own.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class TemplateProviderDomainTests
{
	private const string THIRD_COMMAND = "show three";

	private static RecordingTemplateProvider Recording(string label, ConcurrentQueue<string> log) => new(label, new EmptyTemplateProvider(), log);

	private static ServiceDescriptor[] DescriptorsOf<T>(ServiceCollection services) => [.. services.Where(static descriptor => descriptor.ServiceType == typeof(T))];

	#region The default builder

	/// <summary>A provider added through the default builder is composed into the default domain and into every keyed domain.</summary>
	[Fact]
	public void AddTemplateProvider_DefaultBuilder_IsSharedByEveryDomain()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).AddTemplateProvider(Covering("shared", FIRST_COMMAND));
		_ = services.AddNetTiller(serviceKey: LAB);
		_ = services.AddNetTiller(serviceKey: OTHER);
		using ServiceProvider provider = Build(services);

		// Act
		ParseOutcome inDefault = Parse(ParserOf(provider, null), FIRST_COMMAND);
		ParseOutcome inLab = Parse(ParserOf(provider, LAB), FIRST_COMMAND);
		ParseOutcome inOther = Parse(ParserOf(provider, OTHER), FIRST_COMMAND);

		// Assert
		Assert.Equal("shared", LabelOf(inDefault));
		Assert.Equal("shared", LabelOf(inLab));
		Assert.Equal("shared", LabelOf(inOther));
	}

	/// <summary>The default builder registers no keyed parser and no keyed provider: a keyed domain falls back to the shared parser.</summary>
	[Fact]
	public void AddTemplateProvider_DefaultBuilder_RegistersNothingKeyed()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).AddTemplateProvider(Covering("shared", FIRST_COMMAND));
		_ = services.AddNetTiller(serviceKey: LAB);
		using ServiceProvider provider = Build(services);

		// Act & Assert
		Assert.DoesNotContain(services, static descriptor => descriptor.IsKeyedService && descriptor.ServiceType == typeof(ICliOutputParser));
		Assert.DoesNotContain(services, static descriptor => descriptor.IsKeyedService && descriptor.ServiceType == typeof(ITextExtractTemplateProvider));
		Assert.Null(provider.GetKeyedService<ICliOutputParser>(LAB));
	}

	#endregion

	#region A keyed builder

	/// <summary>A provider added through a keyed builder is composed into that domain only: the default domain and another keyed domain do not see it.</summary>
	[Fact]
	public void AddTemplateProvider_KeyedBuilder_IsComposedIntoThatDomainOnly()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		_ = services.AddNetTiller(serviceKey: LAB).AddTemplateProvider(Covering("lab", FIRST_COMMAND));
		_ = services.AddNetTiller(serviceKey: OTHER);
		using ServiceProvider provider = Build(services);

		// Act
		ParseOutcome inLab = Parse(ParserOf(provider, LAB), FIRST_COMMAND);
		ParseOutcome inDefault = Parse(ParserOf(provider, null), FIRST_COMMAND);
		ParseOutcome inOther = Parse(ParserOf(provider, OTHER), FIRST_COMMAND);

		// Assert
		Assert.Equal("lab", LabelOf(inLab));
		Assert.Equal(ParseStatus.TemplateNotFound, inDefault.Status);
		Assert.Equal(ParseStatus.TemplateNotFound, inOther.Status);
	}

	/// <summary>A keyed parser and a keyed provider exist for a domain that has a provider of its own, and only for it.</summary>
	[Fact]
	public void AddTemplateProvider_KeyedBuilder_RegistersAKeyedParserForThatDomainOnly()
	{
		// Arrange
		ServiceCollection services = [];
		LibraryTemplateProvider lab = Covering("lab", FIRST_COMMAND);
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		_ = services.AddNetTiller(serviceKey: LAB).AddTemplateProvider(lab);
		_ = services.AddNetTiller(serviceKey: OTHER);
		using ServiceProvider provider = Build(services);

		// Act & Assert
		Assert.IsType<TextExtractCliOutputParser>(provider.GetKeyedService<ICliOutputParser>(LAB));
		Assert.Same(lab, provider.GetKeyedService<ITextExtractTemplateProvider>(LAB));
		Assert.Null(provider.GetKeyedService<ICliOutputParser>(OTHER));
		Assert.Null(provider.GetKeyedService<ITextExtractTemplateProvider>(OTHER));
		Assert.Equal("TemplateEngineRouter", provider.GetRequiredService<ICliOutputParser>().GetType().Name);
		_ = Assert.Single(DescriptorsOf<ICliOutputParser>(services), static descriptor => !descriptor.IsKeyedService);
	}

	/// <summary>The keyed domain composes the shared providers and its own in the order they were added, interleaved; the default domain sees the shared ones only.</summary>
	[Fact]
	public void AddTemplateProvider_SharedAndKeyed_AreComposedInRegistrationOrderForTheKeyedDomain()
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		INetTillerBuilder lab = services.AddNetTiller(serviceKey: LAB);
		_ = builder.AddTemplateProvider(Covering("shared1", FIRST_COMMAND));
		_ = lab.AddTemplateProvider(Covering("lab", FIRST_COMMAND, SECOND_COMMAND));
		_ = builder.AddTemplateProvider(Covering("shared2", SECOND_COMMAND, THIRD_COMMAND));
		using ServiceProvider provider = Build(services);
		ICliOutputParser inLab = ParserOf(provider, LAB);
		ICliOutputParser inDefault = ParserOf(provider, null);

		// Act & Assert
		Assert.Equal(["shared1", "lab", "shared2"], [LabelOf(Parse(inLab, FIRST_COMMAND)), LabelOf(Parse(inLab, SECOND_COMMAND)), LabelOf(Parse(inLab, THIRD_COMMAND))]);
		Assert.Equal(["shared1", "shared2", "shared2"], [LabelOf(Parse(inDefault, FIRST_COMMAND)), LabelOf(Parse(inDefault, SECOND_COMMAND)), LabelOf(Parse(inDefault, THIRD_COMMAND))]);
	}

	/// <summary>The keyed domain asks the providers of the host first and the packs last, around its own provider.</summary>
	[Fact]
	public void AddTemplateProvider_KeyedBuilder_IsBetweenTheHostProvidersAndThePacks()
	{
		// Arrange
		ConcurrentQueue<string> log = new();
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static templates => templates.AddAristaTemplates(), options => options.Providers.Add(Recording("host", log)));
		_ = services.AddNetTiller(serviceKey: LAB).AddTemplateProvider(Recording("lab", log));
		using ServiceProvider provider = Build(services);

		// Act
		ParseOutcome inLab = ParserOf(provider, LAB).TryParse(ARISTA_PLATFORM, ARISTA_HOSTNAME_COMMAND, ARISTA_HOSTNAME_OUTPUT, cancellationToken: TestContext.Current.CancellationToken);
		string[] labOrder = [.. log];
		log.Clear();
		ParseOutcome inDefault = ParserOf(provider, null).TryParse(ARISTA_PLATFORM, ARISTA_HOSTNAME_COMMAND, ARISTA_HOSTNAME_OUTPUT, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, inLab.Status);
		Assert.Equal(["host", "lab"], labOrder);
		Assert.Equal(ParseStatus.Parsed, inDefault.Status);
		Assert.Equal(["host"], log);
	}

	/// <summary>The chain of NetTiller of the keyed domain parses with the provider of the domain.</summary>
	[Fact]
	public void AddTemplateProvider_KeyedBuilder_ChainOfTheDomainParsesWithIt()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		_ = services.AddNetTiller(serviceKey: LAB).AddTemplateProvider(Covering("lab", FIRST_COMMAND));
		using ServiceProvider provider = Build(services);
		StructuredOutputParserChain chain = provider.GetRequiredKeyedService<StructuredOutputParserChain>(LAB);

		// Act
		StructuredParseOutcome outcome = chain.TryParse(PLATFORM, FIRST_COMMAND, "x\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(StructuredParseStatus.Parsed, outcome.Status);
		Assert.Equal("x", outcome.Node![0]!["lab"]!.GetValue<string>());
	}

	/// <summary>A provider of a keyed domain does not change the default domain: its provider is still the single source, unwrapped.</summary>
	[Fact]
	public void AddTemplateProvider_OnlyKeyedProviders_LeaveTheDefaultCompositionAsItWas()
	{
		// Arrange
		ServiceCollection services = [];
		EmptyTemplateProvider hostProvider = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }, options => options.Providers.Add(hostProvider));
		_ = services.AddNetTiller(serviceKey: LAB).AddTemplateProvider(Covering("lab", FIRST_COMMAND));
		using ServiceProvider provider = Build(services);

		// Act & Assert
		Assert.Same(hostProvider, provider.GetRequiredService<ITextExtractTemplateProvider>());
		Assert.IsType<CompositeTemplateProvider>(provider.GetRequiredKeyedService<ITextExtractTemplateProvider>(LAB));
	}

	#endregion

	#region The same provider in the default domain and a keyed domain

	/// <summary>The same type added to the default domain and to a keyed domain is composed once into each domain, and the container creates one instance.</summary>
	[Fact]
	public void AddTemplateProviderOfT_DefaultAndKeyedDomain_IsAskedOncePerDomain()
	{
		// Arrange
		ConcurrentQueue<string> log = new();
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).AddTemplateProvider<AlphaTemplateProvider>();
		_ = services.AddNetTiller(serviceKey: LAB).AddTemplateProvider<AlphaTemplateProvider>();
		using ServiceProvider provider = Build(services, log);

		// Act
		_ = Parse(ParserOf(provider, LAB), UNKNOWN_COMMAND);
		string[] inLab = [.. log];
		log.Clear();
		_ = Parse(ParserOf(provider, null), UNKNOWN_COMMAND);

		// Assert
		Assert.Equal([AlphaTemplateProvider.LABEL], inLab);
		Assert.Equal([AlphaTemplateProvider.LABEL], log);
	}

	/// <summary>The same instance added to the default domain and to a keyed domain is composed once into each domain.</summary>
	[Fact]
	public void AddTemplateProvider_SameInstanceInDefaultAndKeyedDomain_IsAskedOncePerDomain()
	{
		// Arrange
		ConcurrentQueue<string> log = new();
		RecordingTemplateProvider shared = Recording("shared", log);
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).AddTemplateProvider(shared);
		_ = services.AddNetTiller(serviceKey: LAB).AddTemplateProvider(shared);
		using ServiceProvider provider = Build(services);

		// Act
		_ = Parse(ParserOf(provider, LAB), UNKNOWN_COMMAND);

		// Assert
		Assert.Equal(["shared"], log);
	}

	/// <summary>A type added to a keyed domain and then to the default domain is also asked once in the keyed domain, and the default domain has it too.</summary>
	[Fact]
	public void AddTemplateProviderOfT_KeyedThenDefault_IsAskedOncePerDomain()
	{
		// Arrange
		ConcurrentQueue<string> log = new();
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		INetTillerBuilder lab = services.AddNetTiller(serviceKey: LAB);
		_ = lab.AddTemplateProvider<AlphaTemplateProvider>();
		_ = builder.AddTemplateProvider<AlphaTemplateProvider>();
		using ServiceProvider provider = Build(services, log);

		// Act
		_ = Parse(ParserOf(provider, LAB), UNKNOWN_COMMAND);
		string[] inLab = [.. log];
		log.Clear();
		_ = Parse(ParserOf(provider, null), UNKNOWN_COMMAND);

		// Assert
		Assert.Equal([AlphaTemplateProvider.LABEL], inLab);
		Assert.Equal([AlphaTemplateProvider.LABEL], log);
	}

	#endregion

	#region UseOutputParser still wins

	/// <summary>A parser that the host chose for the default domain stays the parser of a keyed domain that adds a provider: the provider cannot switch the domain back to TextExtract.</summary>
	[Fact]
	public void AddTemplateProvider_KeyedBuilderWithAHostParser_KeepsTheHostParser()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).UseOutputParser<ReplacementCliOutputParser>();
		_ = services.AddNetTiller(serviceKey: LAB).AddTemplateProvider(Covering("lab", FIRST_COMMAND));
		using ServiceProvider provider = Build(services);

		// Act
		ICliOutputParser inLab = ParserOf(provider, LAB);

		// Assert
		Assert.IsType<ReplacementCliOutputParser>(inLab);
		Assert.Same(provider.GetRequiredService<ICliOutputParser>(), inLab);
	}

	/// <summary>A parser that a keyed builder chooses wins over the parser of its provider, whether <c>UseOutputParser</c> is called before or after <c>AddTemplateProvider</c>.</summary>
	/// <param name="useParserFirst">Whether <c>UseOutputParser</c> is called first.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void UseOutputParser_KeyedBuilder_WinsOverAddTemplateProviderInEitherOrder(bool useParserFirst)
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		INetTillerBuilder lab = services.AddNetTiller(serviceKey: LAB);
		if (useParserFirst)
		{
			_ = lab.UseOutputParser<ReplacementCliOutputParser>().AddTemplateProvider(Covering("lab", FIRST_COMMAND));
		}
		else
		{
			_ = lab.AddTemplateProvider(Covering("lab", FIRST_COMMAND)).UseOutputParser<ReplacementCliOutputParser>();
		}

		using ServiceProvider provider = Build(services);

		// Act & Assert
		Assert.IsType<ReplacementCliOutputParser>(provider.GetRequiredKeyedService<ICliOutputParser>(LAB));
		_ = Assert.Single(services, static descriptor => descriptor.IsKeyedService && descriptor.ServiceType == typeof(ICliOutputParser));
		Assert.Equal("TemplateEngineRouter", provider.GetRequiredService<ICliOutputParser>().GetType().Name);
	}

	#endregion
}
