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
public sealed class TemplateProviderDomainTests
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

	#region A keyed engine and a keyed provider of one domain

	// The fixed text of the problem of a credential domain whose parser a keyed template provider and a keyed template engine both want to supply, written out here so that a change of the wording is a deliberate change of this test.
	private const string PARSER_TAKEN = "The credential domain has a template provider and a template engine of its own, and only one of them can supply its output parser, so the other one is never asked. Use one of them for the credential domain, or choose its output parser with UseOutputParser.";

	private const string CORE_OWNER = "GoldBull.NetTiller.Core";

	private const string TEXTEXTRACT_OWNER = "GoldBull.NetTiller.Templates.TextExtract";

	/// <summary>
	/// A keyed engine and a keyed provider of one credential domain are not both asked: whichever registered the keyed parser first would silently hide the other. The second verb to run records a problem with fixed text, with the
	/// credential domain as the key, in either order: the verb of the provider records it under the owner of TextExtract, the engine under the owner of the core.
	/// </summary>
	/// <param name="engineFirst">Whether the keyed engine is registered before the keyed provider.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void AddTemplateProvider_AndAKeyedEngineOfOneDomain_AreAProblemThatNamesTheDomain_InEitherOrder(bool engineFirst)
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		INetTillerBuilder lab = services.AddNetTiller(serviceKey: LAB);
		if (engineFirst)
		{
			_ = lab.UseCustomEngineTemplates("custom-format", "custom_os").AddTemplateProvider(Covering("lab", FIRST_COMMAND));
		}
		else
		{
			_ = lab.AddTemplateProvider(Covering("lab", FIRST_COMMAND)).UseCustomEngineTemplates("custom-format", "custom_os");
		}

		// Act
		using ServiceProvider provider = Build(services);

		// Assert
		Assert.Equal(
			new FeatureFinding("template-engine", LAB, LAB, FeatureSeverity.Problem, PARSER_TAKEN, engineFirst ? TEXTEXTRACT_OWNER : CORE_OWNER),
			Assert.Single(provider.GetRequiredService<FeatureCatalog>().OpenProblems));
	}

	/// <summary>
	/// A keyed engine (E), a keyed provider (P) and a parser that the host chose for the domain with <c>UseOutputParser</c> (U), in every order of the calls that is worth distinguishing: without U the second verb records the problem and it stays open;
	/// with U before, between or after the verbs the parser of the host is the parser of the domain and no problem is left open, because U after both verbs settles the problem that they wrote.
	/// </summary>
	/// <param name="order">The calls in order: E for the engine, P for the provider, U for the parser of the host.</param>
	[Theory]
	[InlineData("EP")]
	[InlineData("PE")]
	[InlineData("UEP")]
	[InlineData("UPE")]
	[InlineData("EUP")]
	[InlineData("PUE")]
	[InlineData("EPU")]
	[InlineData("PEU")]
	public void KeyedEngineKeyedProviderAndHostParser_InAnyOrder_LeaveTheProblemOpenOnlyWhenTheHostChoseNoParser(string order)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(order);
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		INetTillerBuilder lab = services.AddNetTiller(serviceKey: LAB);
		foreach (char step in order)
		{
			_ = step switch
			{
				'E' => lab.UseCustomEngineTemplates("custom-format", "custom_os"),
				'P' => lab.AddTemplateProvider(Covering("lab", FIRST_COMMAND)),
				_ => lab.UseOutputParser<ReplacementCliOutputParser>(),
			};
		}

		// Act
		using ServiceProvider provider = Build(services);

		// Assert
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		if (order.Contains('U', StringComparison.Ordinal))
		{
			Assert.Empty(catalog.OpenProblems);
			_ = Assert.IsType<ReplacementCliOutputParser>(provider.GetRequiredKeyedService<ICliOutputParser>(LAB));
		}
		else
		{
			FeatureFinding open = Assert.Single(catalog.OpenProblems);
			Assert.Equal((LAB, PARSER_TAKEN), (open.Domain, open.Text));
		}
	}

	/// <summary>
	/// Verifies that the settling of the problem by the parser of the host touches that problem only: a problem of another domain with the same text, and a problem of the same domain and seam with another text, stay open.
	/// </summary>
	[Fact]
	public void UseOutputParser_KeyedBuilder_SettlesTheConflictOfItsDomainOnly()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		INetTillerBuilder lab = services.AddNetTiller(serviceKey: LAB).UseCustomEngineTemplates("custom-format", "custom_os").AddTemplateProvider(Covering("lab", FIRST_COMMAND));
		_ = services.AddNetTiller(serviceKey: OTHER).UseCustomEngineTemplates("other-format", "other_os").AddTemplateProvider(Covering("other", FIRST_COMMAND));
		_ = lab.RecordFinding("template-engine", LAB, FeatureSeverity.Problem, "Another problem of the same domain on the same seam.", "Contoso.Engine");

		// Act
		_ = lab.UseOutputParser<ReplacementCliOutputParser>();
		using ServiceProvider provider = Build(services);

		// Assert
		FeatureFinding[] open = [.. provider.GetRequiredService<FeatureCatalog>().OpenProblems.OrderBy(static finding => finding.Domain, StringComparer.Ordinal)];
		Assert.Equal([(LAB, "Another problem of the same domain on the same seam."), (OTHER, PARSER_TAKEN)], open.Select(static finding => (finding.Domain!, finding.Text)));
	}

	/// <summary>
	/// A keyed engine of a domain whose name differs only in case is another domain: the keyed provider of <c>lab</c> after the keyed engine of <c>Lab</c> is no conflict, and a keyed parser that was registered by factory for <c>lab</c> is not the
	/// router of the engine of <c>Lab</c>.
	/// </summary>
	[Fact]
	public void AddTemplateProvider_KeyedBuilder_ComparesTheNameOfTheDomainExactly()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		_ = services.AddNetTiller(serviceKey: "Lab").UseCustomEngineTemplates("custom-format", "custom_os");
		services.TryAddKeyedSingleton<ICliOutputParser>(LAB, static (_, _) => new ReplacementCliOutputParser());

		// Act
		_ = services.AddNetTiller(serviceKey: LAB).AddTemplateProvider(Covering("lab", FIRST_COMMAND));
		using ServiceProvider provider = Build(services);

		// Assert
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
	}

	/// <summary>The first provider of a domain is found by the name of the domain exactly: a provider that was added for <c>Lab</c> does not make the first provider of <c>lab</c> a later one, so its conflict with the keyed engine of <c>lab</c> is reported.</summary>
	[Fact]
	public void AddTemplateProvider_KeyedBuilder_TheFirstProviderOfADomainIsFoundByTheExactName()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		_ = services.AddNetTiller(serviceKey: LAB).UseCustomEngineTemplates("custom-format", "custom_os");
		_ = services.AddNetTiller(serviceKey: "Lab").AddTemplateProvider(Covering("upper", FIRST_COMMAND));

		// Act
		_ = services.AddNetTiller(serviceKey: LAB).AddTemplateProvider(Covering("lab", FIRST_COMMAND));
		using ServiceProvider provider = Build(services);

		// Assert
		Assert.Equal(LAB, Assert.Single(provider.GetRequiredService<FeatureCatalog>().OpenProblems).Domain);
	}

	/// <summary>A keyed parser of another domain whose name differs only in case is not the parser of this domain: the host parser of <c>Lab</c>, registered last, does not hide the router of the keyed engine of <c>lab</c> from the provider of <c>lab</c>, so the conflict of <c>lab</c> is reported.</summary>
	[Fact]
	public void AddTemplateProvider_KeyedBuilder_JudgesTheKeyedParserOfItsOwnDomainOnly()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		_ = services.AddNetTiller(serviceKey: LAB).UseCustomEngineTemplates("custom-format", "custom_os");
		_ = services.AddNetTiller(serviceKey: "Lab").UseOutputParser<ReplacementCliOutputParser>();

		// Act
		_ = services.AddNetTiller(serviceKey: LAB).AddTemplateProvider(Covering("lab", FIRST_COMMAND));
		using ServiceProvider provider = Build(services);

		// Assert
		Assert.Equal(LAB, Assert.Single(provider.GetRequiredService<FeatureCatalog>().OpenProblems).Domain);
	}

	/// <summary>The keyed parser that is in force is the last one registered: a host that registered its parser by type after the router of the engine has chosen the parser of the domain, so the provider that follows is no conflict.</summary>
	[Fact]
	public void AddTemplateProvider_KeyedBuilder_JudgesTheLastRegisteredKeyedParser()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		INetTillerBuilder lab = services.AddNetTiller(serviceKey: LAB).UseCustomEngineTemplates("custom-format", "custom_os");
		services.AddKeyedSingleton<ICliOutputParser, ReplacementCliOutputParser>(LAB);

		// Act
		_ = lab.AddTemplateProvider(Covering("lab", FIRST_COMMAND));
		using ServiceProvider provider = Build(services);

		// Assert
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
	}

	/// <summary>Several keyed providers of one domain after the keyed engine record the problem once: the first provider of the domain finds the conflict, and the providers after it would only repeat it.</summary>
	[Fact]
	public void AddTemplateProvider_SeveralKeyedProvidersAfterAKeyedEngine_RecordTheProblemOnce()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		_ = services.AddNetTiller(serviceKey: LAB).UseCustomEngineTemplates("custom-format", "custom_os").AddTemplateProvider(Covering("lab", FIRST_COMMAND)).AddTemplateProvider(Covering("lab-two", FIRST_COMMAND)).AddTemplateProvider<AlphaTemplateProvider>();

		// Act
		using ServiceProvider provider = Build(services, new ConcurrentQueue<string>());

		// Assert
		_ = Assert.Single(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
	}

	/// <summary>The problem names the credential domain with the key of its finding: a name outside the name grammar is held to it, in either order, so that the record helper never refuses the finding.</summary>
	/// <param name="engineFirst">Whether the keyed engine is registered before the keyed provider.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void AddTemplateProvider_AndAKeyedEngineOfADomainWhoseNameIsOutsideTheNameGrammar_RecordTheProblemWithAValidKey(bool engineFirst)
	{
		// Arrange
		const string DOMAIN = "lab domain!";
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		INetTillerBuilder keyed = services.AddNetTiller(serviceKey: DOMAIN);
		if (engineFirst)
		{
			_ = keyed.UseCustomEngineTemplates("custom-format", "custom_os").AddTemplateProvider(Covering("lab", FIRST_COMMAND));
		}
		else
		{
			_ = keyed.AddTemplateProvider(Covering("lab", FIRST_COMMAND)).UseCustomEngineTemplates("custom-format", "custom_os");
		}

		// Act
		using ServiceProvider provider = Build(services);

		// Assert
		FeatureFinding problem = Assert.Single(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
		Assert.Equal(("lab_domain_", DOMAIN), (problem.Key, problem.Domain));
	}

	/// <summary>A keyed provider beside the engine of the default domain, which is the usual composition, is no conflict: the keyed parser belongs to the provider and the engine of the container serves the other platforms.</summary>
	[Fact]
	public void AddTemplateProvider_KeyedBuilder_WithTheEngineOfTheDefaultDomainOnly_IsNoProblem()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		_ = services.AddNetTiller(serviceKey: LAB).AddTemplateProvider(Covering("lab", FIRST_COMMAND)).AddTemplateProvider(Covering("lab-two", FIRST_COMMAND));

		// Act
		using ServiceProvider provider = Build(services);

		// Assert
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
		_ = Assert.IsType<TextExtractCliOutputParser>(provider.GetRequiredKeyedService<ICliOutputParser>(LAB));
	}

	#endregion
}
