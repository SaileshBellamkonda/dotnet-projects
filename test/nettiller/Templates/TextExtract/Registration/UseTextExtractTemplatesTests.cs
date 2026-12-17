// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;
using static GoldBull.NetTiller.Templates.TextExtract.Registration.TemplateProviderHosts;

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

/// <summary>
/// Tests of <c>UseTextExtractTemplates</c>: what it registers, which platforms the engine claims, how repeated calls and a second call behave, what it writes to the feature log, and that a parser of the host still wins.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class UseTextExtractTemplatesTests
{
	private const string OWNER = "Contoso.Templates";
	private const string ENGINE_OWNER = "GoldBull.NetTiller.Templates.TextExtract";
	private const string CORE_OWNER = "GoldBull.NetTiller.Core";
	private const string SEAM = "template-engine";
	private const string PACK_SEAM = "template-pack";
	private const string SELECTION_REPLACED = "The selection replaced an earlier selection of the same builder.";
	private const string CLAIM_TEXT = "Two registered template engines claim this platform. An engine that holds a template pack for it answers it before an engine that lists it as content of its own, and of two engines of the same kind the one that was registered later answers it.";

	private static ServiceCollection Configure(Action<INetTillerBuilder> verbs)
	{
		ServiceCollection services = [];
		verbs(services.AddNetTillerWithDefaultDrivers());
		return services;
	}

	private static FeatureCatalog CatalogOf(ServiceProvider provider) => provider.GetRequiredService<FeatureCatalog>();

	private static string[] PlatformsOf(ServiceProvider provider) => [.. Assert.Single(provider.GetServices<TemplateEngineRegistration>()).Platforms];

	private static TextExtractCliOutputParser ParserOverProviderOf(ServiceProvider provider) => new(provider.GetRequiredService<ITextExtractTemplateProvider>());

	#region What is registered

	/// <summary>Verifies that one engine is registered for the format and the owner of TextExtract, and that with no pack it claims no platform: the engine holds no template of its own, so it has no platform to claim.</summary>
	[Fact]
	public void UseTextExtractTemplates_Default_RegistersOneEngineThatClaimsNoPlatform()
	{
		// Arrange
		ServiceCollection services = Configure(static builder => builder.UseTextExtractTemplates(static _ => { }));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		TemplateEngineRegistration registration = Assert.Single(provider.GetServices<TemplateEngineRegistration>());

		// Assert
		Assert.Equal("textextract", registration.Format);
		Assert.Equal(ENGINE_OWNER, registration.Owner);
		Assert.Empty(registration.Platforms);
	}

	/// <summary>Verifies that a platform of a readable pack is claimed once, whatever its case, and in the spelling of the pack.</summary>
	[Fact]
	public void UseTextExtractTemplates_WithAReadablePack_ClaimsItsPlatformsOnce()
	{
		// Arrange
		ServiceCollection services = Configure(static builder => builder.UseTextExtractTemplates(static templates => templates.AddPack(OWNER, EnginePacks.Readable("some-pack", "ARISTA_EOS", "acme_os", "Acme_OS"))));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		string[] claimed = PlatformsOf(provider);

		// Assert
		Assert.Equal(["ARISTA_EOS", "acme_os"], claimed);
	}

	/// <summary>Verifies that the engine claims the platforms of its readable packs only, and not those of a provider of the options.</summary>
	[Fact]
	public void UseTextExtractTemplates_WithAProviderAndAPack_ClaimsTheReadablePackPlatformsOnly()
	{
		// Arrange
		ServiceCollection services = Configure(static builder => builder.UseTextExtractTemplates(
			static templates => templates.AddPack(OWNER, EnginePacks.Readable("some-pack", "acme_os", "beta_os")),
			static options => options.Providers.Add(Covering("a", FIRST_COMMAND))));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["acme_os", "beta_os"], PlatformsOf(provider).Order(StringComparer.Ordinal));
	}

	/// <summary>Verifies that a pack that has no variant in the format of TextExtract claims no platform, and that the registration reports it as a problem on the pack seam, named by pack, engine and platform.</summary>
	[Fact]
	public void UseTextExtractTemplates_WithAnUnreadablePack_ClaimsNothingForItAndReportsIt()
	{
		// Arrange
		ServiceCollection services = Configure(static builder => builder.UseTextExtractTemplates(static templates => templates.AddPack(OWNER, EnginePacks.In("other-format", "foreign-pack", "zeta_os"))));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.DoesNotContain("zeta_os", PlatformsOf(provider), StringComparer.OrdinalIgnoreCase);
		FeatureFinding problem = Assert.Single(CatalogOf(provider).OpenProblems);
		Assert.Equal(PACK_SEAM, problem.Seam);
		Assert.Equal("foreign-pack.textextract.zeta_os", problem.Key);
	}

	/// <summary>Verifies that the packs that reach the registration are the packs that are held after the operations of the host were applied: a pack that was removed is neither claimed nor reported.</summary>
	[Fact]
	public void UseTextExtractTemplates_WithAPackThatWasRemoved_RegistersAndReportsNothingForIt()
	{
		// Arrange
		ServiceCollection services = Configure(static builder => builder.UseTextExtractTemplates(
			static templates => templates
				.AddPack(OWNER, EnginePacks.In("other-format", "foreign-pack", "zeta_os"))
				.AddPack(OWNER, EnginePacks.Readable("removed-pack", "acme_os"))
				.RemovePack(OWNER, "foreign-pack")
				.RemovePack(OWNER, "removed-pack")));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Empty(PlatformsOf(provider));
		Assert.Empty(CatalogOf(provider).OpenProblems);
	}

	/// <summary>Verifies that the container resolves one provider and one parser, and that the parser parses a command of a vendor pack and, as the only engine, answers a driver platform without templates with its own text for a missing template.</summary>
	[Fact]
	public void UseTextExtractTemplates_WithAVendorPack_ParsesThePlatformOfThePackThroughTheContainerParser()
	{
		// Arrange
		ServiceCollection services = Configure(static builder => builder.UseTextExtractTemplates(static templates => templates.AddAristaTemplates()));
		using ServiceProvider provider = services.BuildServiceProvider();
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome parsed = parser.TryParse(ARISTA_PLATFORM, ARISTA_HOSTNAME_COMMAND, ARISTA_HOSTNAME_OUTPUT, cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome withoutTemplates = parser.TryParse("cisco_xe", "show version", "Cisco IOS Software\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Same(parser, provider.GetRequiredService<ICliOutputParser>());
		Assert.Equal(ParseStatus.Parsed, parsed.Status);
		Assert.NotEmpty(parsed.Records);
		Assert.Equal(ParseStatus.TemplateNotFound, withoutTemplates.Status);
		Assert.Equal("No template matches the platform and the command.", withoutTemplates.Error);
		Assert.IsType<PackTemplateProvider>(provider.GetRequiredService<ITextExtractTemplateProvider>());
	}

	/// <summary>Verifies the rule for a named template with one engine: a platform that the engine does not claim goes to the engine all the same, which answers for a template that it does not know with its own text.</summary>
	[Fact]
	public void UseTextExtractTemplates_NamedTemplateOnAnUnclaimedPlatform_IsAskedOfTheOnlyEngine()
	{
		// Arrange
		ServiceCollection services = Configure(static builder => builder.UseTextExtractTemplates(static _ => { }, static options => options.Providers.Add(Covering("a", FIRST_COMMAND))));
		using ServiceProvider provider = services.BuildServiceProvider();
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome named = parser.TryParse(PLATFORM, "ignored", "x\n", templateName: "no_such_template", cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome byCommand = parser.TryParse(PLATFORM, FIRST_COMMAND, "x\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, named.Status);
		Assert.Equal("The named template is not known.", named.Error);
		Assert.Equal("a", LabelOf(byCommand));
	}

	/// <summary>Verifies that with a second engine registered a platform that no engine claims is a missing template without text of its own, a named template included: the router cannot tell which engine to ask.</summary>
	[Fact]
	public void UseTextExtractTemplates_WithASecondEngine_ANamedTemplateOnAnUnclaimedPlatform_IsAMissingTemplateWithoutText()
	{
		// Arrange
		ServiceCollection services = Configure(static builder => builder
			.UseTextExtractTemplates(static _ => { }, static options => options.Providers.Add(Covering("a", FIRST_COMMAND)))
			.UseCustomEngineTemplates("custom-format", "custom_os"));
		using ServiceProvider provider = services.BuildServiceProvider();
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome named = parser.TryParse(PLATFORM, "ignored", "x\n", templateName: "no_such_template", cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome byCommand = parser.TryParse(PLATFORM, FIRST_COMMAND, "x\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, named.Status);
		Assert.Null(named.Error);
		Assert.Equal(ParseStatus.TemplateNotFound, byCommand.Status);
		Assert.Null(byCommand.Error);
	}

	#endregion

	#region The feature log

	/// <summary>Verifies that the seam is classified as one engine for each key, written here as the enumeration member, and that the verb records the engine on it for the whole container, under the format and the owner of TextExtract.</summary>
	[Fact]
	public void UseTextExtractTemplates_Default_RecordsTheEngineOnAnExclusivePerKeySeamForTheContainer()
	{
		// Arrange
		ServiceCollection services = Configure(static builder => builder.UseTextExtractTemplates(static _ => { }));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = CatalogOf(provider);

		// Assert
		Assert.Equal(SeamKind.ExclusivePerKey, catalog.KindOf(SEAM));
		Assert.Equal([new FeatureRecord(SEAM, "textextract", FeatureAction.Selected, FeatureScope.Container, null, ENGINE_OWNER)], catalog.Effective.Where(static record => record.Seam == SEAM));
		Assert.DoesNotContain(catalog.Findings, static finding => finding.Seam == SEAM);
	}

	/// <summary>Verifies that the owner constant of the verbs is the name of the assembly, written as a literal.</summary>
	[Fact]
	public void Owner_IsTheFullNameOfTheAssembly()
	{
		// Act
		string assembly = typeof(TextExtractCliOutputParser).Assembly.GetName().Name!;

		// Assert
		Assert.Equal("GoldBull.NetTiller.Templates.TextExtract", NetTillerTextExtractBuilderExtensions.OWNER);
		Assert.Equal(NetTillerTextExtractBuilderExtensions.OWNER, assembly);
	}

	#endregion

	#region A parser of the host

	/// <summary>Verifies that a parser the host chose wins over the engine of the default domain whether it is chosen before or after the verb.</summary>
	/// <param name="before">Whether the host chose its parser before it called the verb.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void UseOutputParser_WinsOverTheEngine_InEitherOrder(bool before)
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		if (before)
		{
			_ = builder.UseOutputParser<ReplacementCliOutputParser>();
		}

		_ = builder.UseTextExtractTemplates(static _ => { });
		if (!before)
		{
			_ = builder.UseOutputParser<ReplacementCliOutputParser>();
		}

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();

		// Assert
		Assert.IsType<ReplacementCliOutputParser>(parser);
	}

	#endregion

	#region Arguments and options

	/// <summary>Verifies that a missing builder or a missing templates callback is refused with the exception that names it.</summary>
	[Fact]
	public void UseTextExtractTemplates_WithAMissingArgument_Throws()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithDefaultDrivers();

		// Act & Assert
		Assert.Equal("builder", Assert.Throws<ArgumentNullException>(static () => NetTillerTextExtractBuilderExtensions.UseTextExtractTemplates(null!, static _ => { })).ParamName);
		Assert.Equal("configureTemplates", Assert.Throws<ArgumentNullException>(() => builder.UseTextExtractTemplates(null!)).ParamName);
	}

	/// <summary>Verifies that options that select no template source are accepted: the engine is registered and claims no platform, because it holds no template of its own.</summary>
	[Fact]
	public void UseTextExtractTemplates_WithNoTemplateSource_RegistersTheEngineThatClaimsNothing()
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		// Act
		_ = builder.UseTextExtractTemplates(static _ => { });
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		TemplateEngineRegistration registration = Assert.Single(provider.GetServices<TemplateEngineRegistration>());
		Assert.Equal("textextract", registration.Format);
		Assert.Empty(registration.Platforms);
	}

	/// <summary>Verifies that a null entry of the providers and a match timeout outside the range of the engine are refused with fixed texts.</summary>
	[Fact]
	public void UseTextExtractTemplates_WithANullProviderOrAnInvalidTimeout_Throws()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithDefaultDrivers();

		// Act
		InvalidOperationException nullProvider = Assert.Throws<InvalidOperationException>(() => builder.UseTextExtractTemplates(static _ => { }, static options => options.Providers.Add(null!)));
		InvalidOperationException timeout = Assert.Throws<InvalidOperationException>(() => builder.UseTextExtractTemplates(static _ => { }, static options => options.MatchTimeout = TimeSpan.Zero));

		// Assert
		Assert.Equal("TextExtractTemplateOptions.Providers contains a null entry.", nullProvider.Message);
		Assert.StartsWith("TextExtractTemplateOptions.MatchTimeout must be greater than zero", timeout.Message, StringComparison.Ordinal);
	}

	#endregion

	#region Platforms that two engines claim

	/// <summary>Verifies that an engine that claims a platform of an engine that was registered before is reported as information for each platform they share, ignoring case, with fixed text, on the template-engine seam, keyed by the platform; TextExtract claims the platforms of the packs of the Arista and Linux packages.</summary>
	[Fact]
	public void UseTextExtractTemplates_AfterAnEngineThatClaimsTheSamePlatform_ReportsEachSharedPlatform()
	{
		// Arrange
		ServiceCollection services = Configure(static builder => builder
			.UseCustomEngineTemplates("custom-format", "ARISTA_EOS", "custom_os", "linux")
			.UseTextExtractTemplates(static templates => templates.AddAristaTemplates().AddLinuxTemplates()));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureFinding[] claims = [.. CatalogOf(provider).Findings.Where(static finding => finding.Text == CLAIM_TEXT)];

		// Assert
		Assert.Equal(["arista_eos", "linux"], claims.Select(static finding => finding.Key).Order(StringComparer.Ordinal));
		Assert.All(claims, static finding => Assert.Equal(new FeatureFinding(SEAM, finding.Key, null, FeatureSeverity.Information, CLAIM_TEXT, CORE_OWNER), finding));
		Assert.Empty(CatalogOf(provider).OpenProblems);
	}

	/// <summary>Verifies that two engines that claim no platform in common produce no claim.</summary>
	[Fact]
	public void UseTextExtractTemplates_AfterAnEngineWithOtherPlatforms_ReportsNoClaim()
	{
		// Arrange
		ServiceCollection services = Configure(static builder => builder
			.UseCustomEngineTemplates("custom-format", "custom_os")
			.UseTextExtractTemplates(static templates => templates.AddAristaTemplates()));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.DoesNotContain(CatalogOf(provider).Findings, static finding => finding.Text == CLAIM_TEXT);
	}

	/// <summary>Verifies that the engine that a call replaces is not a second engine: the repeated call claims the same platforms and reports no claim.</summary>
	[Fact]
	public void UseTextExtractTemplates_Repeated_ReportsNoClaimAgainstItself()
	{
		// Arrange
		ServiceCollection services = Configure(static builder => builder.UseTextExtractTemplates(static templates => templates.AddAristaTemplates()).UseTextExtractTemplates(static templates => templates.AddAristaTemplates()));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["arista_eos"], PlatformsOf(provider));
		Assert.DoesNotContain(CatalogOf(provider).Findings, static finding => finding.Text == CLAIM_TEXT);
	}

	/// <summary>Verifies that an engine of a credential domain with a service key is not a claim: the keyed domain answers its own platforms on purpose.</summary>
	[Fact]
	public void UseTextExtractTemplates_AfterAKeyedEngineWithTheSamePlatform_ReportsNoClaim()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: LAB).UseCustomEngineTemplates("custom-format", "arista_eos");
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static templates => templates.AddAristaTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.DoesNotContain(CatalogOf(provider).Findings, static finding => finding.Text == CLAIM_TEXT);
	}

	#endregion
}
