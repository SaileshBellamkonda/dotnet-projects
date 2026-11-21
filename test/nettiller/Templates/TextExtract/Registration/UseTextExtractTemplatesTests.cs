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
public sealed class UseTextExtractTemplatesTests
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

	#region Repeated calls and a second call

	/// <summary>Verifies that repeated identical calls are idempotent: one registration of the engine, one provider and one parser, one item in force, and each repeat reported as information that the selection replaced the earlier one.</summary>
	[Fact]
	public void UseTextExtractTemplates_RepeatedCalls_AreIdempotent()
	{
		// Arrange
		ServiceCollection services = Configure(static builder => builder
			.UseTextExtractTemplates(static templates => templates.AddPack(OWNER, EnginePacks.Readable("some-pack", "acme_os")))
			.UseTextExtractTemplates(static templates => templates.AddPack(OWNER, EnginePacks.Readable("some-pack", "acme_os")))
			.UseTextExtractTemplates(static templates => templates.AddPack(OWNER, EnginePacks.Readable("some-pack", "acme_os"))));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = CatalogOf(provider);

		// Assert
		Assert.Equal(["acme_os"], PlatformsOf(provider));
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(ITextExtractTemplateProvider));
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(ICliOutputParser));
		Assert.Single(catalog.Effective, static record => record.Seam == SEAM);
		Assert.Equal([FeatureAction.Selected, FeatureAction.Replaced, FeatureAction.Replaced], catalog.History.Where(static record => record.Seam == SEAM).Select(static record => record.Action));
		FeatureFinding[] information = [.. catalog.Findings.Where(static finding => finding.Seam == SEAM)];
		Assert.Equal(2, information.Length);
		Assert.All(information, static finding => Assert.Equal(new FeatureFinding(SEAM, "textextract", null, FeatureSeverity.Information, SELECTION_REPLACED, ENGINE_OWNER), finding));
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>Verifies that a second call replaces the first as a whole: the platforms of its packs and the sources of its options, and nothing of the first call is left in force.</summary>
	[Fact]
	public void UseTextExtractTemplates_ASecondCall_ReplacesThePacksAndTheSourcesOfTheFirst()
	{
		// Arrange
		ServiceCollection services = Configure(static builder => builder
			.UseTextExtractTemplates(static templates => templates.AddPack(OWNER, EnginePacks.Readable("first-pack", "alpha_os")), static options => options.Providers.Add(Covering("a", FIRST_COMMAND)))
			.UseTextExtractTemplates(static templates => templates.AddPack(OWNER, EnginePacks.Readable("second-pack", "beta_os")), static options => options.Providers.Add(Covering("b", FIRST_COMMAND))));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		string[] claimed = PlatformsOf(provider);
		TextExtractCliOutputParser parser = ParserOverProviderOf(provider);

		// Assert
		Assert.Contains("beta_os", claimed, StringComparer.Ordinal);
		Assert.DoesNotContain("alpha_os", claimed, StringComparer.OrdinalIgnoreCase);
		Assert.Equal("b", LabelOf(Parse(parser, FIRST_COMMAND)));
	}

	/// <summary>Verifies that only the registration of this package is replaced: an engine that another package registered under the same format id stays registered beside it.</summary>
	[Fact]
	public void UseTextExtractTemplates_AfterAnotherPackageRegisteredTheSameFormat_KeepsThatRegistration()
	{
		// Arrange
		ServiceCollection services = Configure(static builder => builder
			.UseCustomEngineTemplates("textextract", "custom_os")
			.UseTextExtractTemplates(static _ => { })
			.UseTextExtractTemplates(static _ => { }));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["Contoso.Engine", ENGINE_OWNER], provider.GetServices<TemplateEngineRegistration>().Select(static registration => registration.Owner).Order(StringComparer.Ordinal));
	}

	/// <summary>Verifies that a second call that is refused leaves the first registration as it was: the invalid pack throws before anything is replaced or recorded.</summary>
	[Fact]
	public void UseTextExtractTemplates_ASecondCallWithAnInvalidPack_ThrowsAndKeepsTheFirstRegistration()
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static templates => templates.AddPack(OWNER, EnginePacks.Readable("first-pack", "alpha_os")));
		int recorded = services.BuildServiceProvider().GetRequiredService<FeatureCatalog>().History.Count;

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => builder.UseTextExtractTemplates(static templates => templates.AddPack(OWNER, EnginePacks.Readable("not a valid pack id", "beta_os"))));

		// Assert
		using ServiceProvider provider = services.BuildServiceProvider();
		Assert.Equal("Id", exception.ParamName);
		Assert.Contains("alpha_os", PlatformsOf(provider), StringComparer.Ordinal);
		Assert.DoesNotContain("beta_os", PlatformsOf(provider), StringComparer.Ordinal);
		Assert.Equal(recorded, CatalogOf(provider).History.Count);
		Assert.Empty(CatalogOf(provider).Findings);
	}

	/// <summary>
	/// Verifies that a refused second call keeps the sources of the first call, as well as its packs: a provider of the refused call is never put in force, whether the call is refused for an invalid pack or for invalid options.
	/// </summary>
	/// <param name="invalidPack">Whether the second call is refused because of a pack that is not valid, or because of the options.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void UseTextExtractTemplates_ARefusedSecondCall_KeepsTheSourcesOfTheFirstCall(bool invalidPack)
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }, static options => options.Providers.Add(Covering("a", FIRST_COMMAND)));

		// Act
		_ = Assert.ThrowsAny<Exception>(() => invalidPack
			? builder.UseTextExtractTemplates(static templates => templates.AddPack(OWNER, EnginePacks.Readable("not a valid pack id", "beta_os")), static options => options.Providers.Add(Covering("b", FIRST_COMMAND)))
			: builder.UseTextExtractTemplates(static _ => { }, static options =>
			{
				options.Providers.Add(Covering("b", FIRST_COMMAND));
				options.MatchTimeout = TimeSpan.Zero;
			}));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal("a", LabelOf(Parse(ParserOverProviderOf(provider), FIRST_COMMAND)));
	}

	/// <summary>
	/// Verifies that a refused call leaves nothing in the feature log, also what the callback of the packs recorded before the call was refused: the single template that it updated or removed, and the pack that it removed and did not hold.
	/// The registration of the earlier call stays.
	/// </summary>
	/// <param name="invalidPack">Whether the call is refused because of a pack that is not valid, or because of the options.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void UseTextExtractTemplates_ARefusedCall_LeavesNoFinding_AndKeepsTheEarlierRegistration(bool invalidPack)
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static templates => templates.AddPack(OWNER, EnginePacks.Readable("first-pack", "alpha_os")));

		// Act
		_ = Assert.ThrowsAny<Exception>(() => builder.UseTextExtractTemplates(
			templates =>
			{
				_ = templates.UpdateTemplate(OWNER, "alpha_os", "show_version", "content").RemoveTemplate(OWNER, "alpha_os", "show_version").RemovePack(OWNER, "absent-pack");
				if (invalidPack)
				{
					_ = templates.AddPack(OWNER, EnginePacks.Readable("not a valid pack id", "beta_os"));
				}
			},
			options => options.MatchTimeout = invalidPack ? null : TimeSpan.Zero));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Empty(CatalogOf(provider).Findings);
		Assert.Empty(CatalogOf(provider).OpenProblems);
		Assert.Contains("alpha_os", PlatformsOf(provider), StringComparer.Ordinal);
	}

	/// <summary>
	/// Verifies that the verb writes the findings that the operations of the callback of the templates held back, in call order, once the engine is registered: the absent pack as information, the update of a template that no pack holds as
	/// a problem and the removal of it as information, under the owner of TextExtract.
	/// </summary>
	[Fact]
	public void UseTextExtractTemplates_WritesTheFindingsOfTheTemplatesCallback_OnceTheEngineIsRegistered()
	{
		// Arrange
		ServiceCollection services = Configure(static builder => builder.UseTextExtractTemplates(static templates => templates
			.RemovePack(OWNER, "absent-pack")
			.UpdateTemplate(OWNER, "alpha_os", "show_version", "content")
			.RemoveTemplate(OWNER, "alpha_os", "show_version")));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = CatalogOf(provider);

		// Assert
		Assert.Equal(["absent-pack", "alpha_os.show_version", "alpha_os.show_version"], catalog.Findings.Select(static finding => finding.Key));
		Assert.Equal([FeatureSeverity.Information, FeatureSeverity.Problem, FeatureSeverity.Information], catalog.Findings.Select(static finding => finding.Severity));
		Assert.All(catalog.Findings, static finding => Assert.Equal(ENGINE_OWNER, finding.Owner));
		_ = Assert.Single(catalog.OpenProblems);
	}

	/// <summary>Verifies that the callback of the templates runs before the callback of the options: the order is part of the contract, because the options are read after the packs were added and removed.</summary>
	[Fact]
	public void UseTextExtractTemplates_RunsTheTemplatesCallbackBeforeTheOptionsCallback()
	{
		// Arrange
		List<string> order = [];
		ServiceCollection services = [];

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(_ => order.Add("templates"), _ => order.Add("options"));

		// Assert
		Assert.Equal(["templates", "options"], order);
	}

	/// <summary>Verifies that the format of a variant is compared ignoring case when the platforms of a pack are claimed, as the registration compares it when it checks the pack: a pack in <c>TextExtract</c> is read and its platform is served.</summary>
	[Fact]
	public void UseTextExtractTemplates_WithAPackWhoseFormatDiffersOnlyInCase_ClaimsThePlatformsOfThePack()
	{
		// Arrange
		ServiceCollection services = Configure(static builder => builder.UseTextExtractTemplates(static templates => templates.AddPack(OWNER, EnginePacks.In("TextExtract", "mixed-pack", "mixed_os"))));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Contains("mixed_os", PlatformsOf(provider), StringComparer.Ordinal);
		Assert.Empty(CatalogOf(provider).OpenProblems);
	}

	/// <summary>Verifies that the cache that the providers of the container share is registered once, however often the verb is called.</summary>
	[Fact]
	public void UseTextExtractTemplates_CalledTwice_RegistersTheTemplateSourceCacheOnce()
	{
		// Arrange
		ServiceCollection services = [];

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).UseTextExtractTemplates(static _ => { });

		// Assert
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(TemplateSourceCache));
	}

	/// <summary>Gets the rows of the theory about a pack with a missing member: the row, and the name that the exception carries.</summary>
	/// <returns>One row for each member that a pack can lack.</returns>
	public static TheoryData<int, string> MissingMemberRows() => new() { { 0, "Platforms" }, { 1, "Variants" }, { 2, "variant" }, { 3, "platform" } };

	/// <summary>Verifies that a pack that lacks a member is refused with the exception that names the member, and not with a failure of the verb itself, and that nothing is registered.</summary>
	/// <param name="row">Which member the pack lacks: its platforms, its variants, one of its variants, or one of its platforms.</param>
	/// <param name="member">The name that the exception must carry.</param>
	[Theory]
	[MemberData(nameof(MissingMemberRows))]
	public void UseTextExtractTemplates_WithAPackThatLacksAMember_ThrowsTheExceptionThatNamesIt_AndRegistersNothing(int row, string member)
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		TemplateVariant[] readable = [new TemplateVariant("textextract", 1, new EmptyTemplateSource())];
		TemplatePack pack = row switch
		{
			0 => new TemplatePack("some-pack", null!, readable),
			1 => new TemplatePack("some-pack", ["acme_os"], null!),
			2 => new TemplatePack("some-pack", ["acme_os"], [null!]),
			_ => new TemplatePack("some-pack", [null!, "acme_os"], readable),
		};

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => builder.UseTextExtractTemplates(templates => templates.AddPack(OWNER, pack)));

		// Assert
		Assert.Equal(member, exception.ParamName);
		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(TemplateEngineRegistration));
		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(ITextExtractTemplateProvider));
	}

	/// <summary>Verifies that a templates callback that throws leaves nothing registered and nothing recorded for the call.</summary>
	[Fact]
	public void UseTextExtractTemplates_WhenTheTemplatesCallbackThrows_RegistersNothing()
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		// Act
		_ = Assert.Throws<InvalidOperationException>(() => builder.UseTextExtractTemplates(static _ => throw new InvalidOperationException("stop")));

		// Assert
		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(TemplateEngineRegistration));
		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(ITextExtractTemplateProvider));
	}

	/// <summary>Verifies that a keyed builder registers the engine for the whole container: the registration, the provider and the router are unkeyed, and the record carries the credential domain with the scope of the container.</summary>
	[Fact]
	public void UseTextExtractTemplates_OnAKeyedBuilder_RegistersTheEngineForTheWholeContainer()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: LAB).UseTextExtractTemplates(static _ => { });

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		_ = PlatformsOf(provider);
		Assert.Empty(provider.GetKeyedServices<TemplateEngineRegistration>(LAB));
		Assert.False(Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(ITextExtractTemplateProvider)).IsKeyedService);
		Assert.NotNull(provider.GetService<ICliOutputParser>());
		Assert.Null(provider.GetKeyedService<ICliOutputParser>(LAB));
		Assert.Equal([new FeatureRecord(SEAM, "textextract", FeatureAction.Selected, FeatureScope.Container, LAB, ENGINE_OWNER)], CatalogOf(provider).Effective.Where(static record => record.Seam == SEAM));
	}

	/// <summary>Verifies that the engine belongs to the whole container: a call from the builder of another credential domain is a problem, as for every selection of the whole container from a second builder.</summary>
	[Fact]
	public void UseTextExtractTemplates_FromTwoBuilders_IsAProblem()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: LAB).UseTextExtractTemplates(static _ => { });

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		FeatureFinding problem = Assert.Single(CatalogOf(provider).OpenProblems);
		Assert.Equal(SEAM, problem.Seam);
		Assert.Equal("textextract", problem.Key);
		Assert.Equal(LAB, problem.Domain);
		Assert.Equal(ENGINE_OWNER, problem.Owner);
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(TemplateEngineRegistration));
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
