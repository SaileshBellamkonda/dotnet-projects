// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;
using static GoldBull.NetTiller.Templates.TextExtract.Registration.TemplateProviderHosts;

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

public sealed partial class UseTextExtractTemplatesTests
{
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
}
