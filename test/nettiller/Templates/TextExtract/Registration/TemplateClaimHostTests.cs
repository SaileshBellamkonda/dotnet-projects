// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Providers;
using static GoldBull.NetTiller.Templates.TextExtract.Providers.PackSamples;
using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;
using static GoldBull.NetTiller.Templates.TextExtract.Registration.SelectingTemplateEngine;

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

/// <summary>
/// Tests of the claim rules on a real host with TextExtract and an engine of a third party: a pack that the engine that holds it cannot read is a problem that names the engine, the pack and the platform and fails the start; two
/// engines that hold a pack for one platform are a problem; an explicit claim answers before a claim of own content; and information never fails the start.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateClaimHostTests
{
	private const string PLATFORM = "arista_eos";

	private const string PACK_COMMAND = "show pack";

	private const string ACME_FORMAT = "acme-format";

	private const string CORE_OWNER = "GoldBull.NetTiller.Core";

	private const string TEXT_ENGINE_OWNER = "Contoso.Templates";

	// The fixed texts of the findings, written out here so that a change of the wording is a deliberate change of this test.
	private const string UNREADABLE_TEXT = "The pack has no variant in a format that the engine reads, and the engine has no content of its own for the platform, so nothing is served for the platform. Add a variant in a format the engine reads, or use an engine that reads the format of the pack.";

	private const string INFORMATION_TEXT = "Two registered template engines claim this platform. An engine that holds a template pack for it answers it before an engine that lists it as content of its own, and of two engines of the same kind the one that was registered later answers it.";

	private const string CLASH_TEXT = "Two registered template engines each hold a template pack for this platform, and only one of them can answer it. Remove the pack from one of the engines, or use one engine for the platform.";

	private static CountingTemplateSource LabelledSource(string label, string platform, string command) =>
		Source(Catalog((platform, command, label + "_t")), new Dictionary<string, string> { [label + "_t"] = Identified(label) });

	// TextExtract with one real pack for the platform, which answers the command with the label "textpack".
	private static INetTillerBuilder UseTextExtractPack(INetTillerBuilder builder) =>
		builder.UseTextExtractTemplates(static templates => templates.AddPack(TEXT_ENGINE_OWNER, Pack("text-pack", LabelledSource("textpack", PLATFORM, PACK_COMMAND), PLATFORM)));

	// The engine of a third party that reads its own format and the format of TextExtract, with one pack of its own format for the platform.
	private static INetTillerBuilder UseEnginePack(INetTillerBuilder builder) =>
		builder.UseSelectingEngineTemplates(ACME_FORMAT, [ACME_FORMAT], [PLATFORM], static templates => templates.AddPack(VENDOR_OWNER, In(ACME_FORMAT, "engine-pack", new EmptyTemplateSource(), [PLATFORM])));

	// The engine of a third party that lists the platform and holds no pack: content of its own.
	private static INetTillerBuilder UseEngineOwnContent(INetTillerBuilder builder) =>
		builder.UseSelectingEngineTemplates(ACME_FORMAT, [ACME_FORMAT], [PLATFORM], static _ => { });

	private static ServiceCollection Chain(bool textExtractFirst, Func<INetTillerBuilder, INetTillerBuilder> textExtract, Func<INetTillerBuilder, INetTillerBuilder> engine)
	{
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		_ = textExtractFirst ? engine(textExtract(builder)) : textExtract(engine(builder));
		return services;
	}

	// What the start of a host does with the problems of the features: the validation of the options of NetTiller, which ValidateOnStart runs and which the first use of the client runs otherwise.
	private static OptionsValidationException? StartFailure(ServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		try
		{
			_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
			return null;
		}
		catch (OptionsValidationException failure)
		{
			return failure;
		}
	}

	private static FeatureFinding[] Findings(ServiceProvider provider, string seam) =>
		[.. provider.GetRequiredService<FeatureCatalog>().Findings.Where(finding => finding.Seam == seam)];

	/// <summary>
	/// Verifies that two engines that each hold a pack for one platform are a problem, in either order of registration, that the host does not start, and that the message of the failure is the one problem.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TwoEnginesThatHoldAPackForOnePlatform_AreAProblemThatFailsTheStart(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, UseTextExtractPack, UseEnginePack);

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["NetTiller feature problem on the seam 'template-engine' (key 'arista_eos'): " + CLASH_TEXT], failure?.Failures);
		Assert.Equal(new FeatureFinding("template-engine", PLATFORM, null, FeatureSeverity.Problem, CLASH_TEXT, CORE_OWNER), Assert.Single(Findings(provider, "template-engine"), static finding => finding.Severity == FeatureSeverity.Problem));
	}

	/// <summary>
	/// Verifies that TextExtract keeps a platform that it holds a pack for when an engine of a third party lists the platform as content of its own, whichever of the two is registered first, with information only, and that the host starts.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void AnEngineThatListsThePlatformAsItsOwn_DoesNotTakeItFromAnEngineThatHoldsAPack(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, UseTextExtractPack, UseEngineOwnContent);

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Null(failure);
		Assert.Equal(new FeatureFinding("template-engine", PLATFORM, null, FeatureSeverity.Information, INFORMATION_TEXT, CORE_OWNER), Assert.Single(Findings(provider, "template-engine"), static finding => finding.Severity == FeatureSeverity.Information && finding.Owner == CORE_OWNER));
		Assert.Equal("textextract:textpack", AnswerOf(provider.GetRequiredService<ICliOutputParser>().TryParse(PLATFORM, PACK_COMMAND, "x\n", cancellationToken: TestContext.Current.CancellationToken)));
	}

	/// <summary>
	/// Verifies that calling the verb of TextExtract again with the same pack is no clash with the call before: one engine is registered, and nothing is written for the platform.
	/// </summary>
	[Fact]
	public void UseTextExtractTemplates_CalledAgainWithTheSamePack_IsNoClashWithItself()
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		// Act
		_ = UseTextExtractPack(UseTextExtractPack(builder));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		_ = Assert.Single(provider.GetServices<TemplateEngineRegistration>());
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
		Assert.DoesNotContain(provider.GetRequiredService<FeatureCatalog>().Findings, static finding => finding.Key == PLATFORM && finding.Owner == CORE_OWNER);
		Assert.Equal("textextract:textpack", AnswerOf(provider.GetRequiredService<ICliOutputParser>().TryParse(PLATFORM, PACK_COMMAND, "x\n", cancellationToken: TestContext.Current.CancellationToken)));
	}

	/// <summary>
	/// Verifies, for the engine that holds a pack of a vendor and the formats it reads, that a pack that the engine cannot read is a problem that names the engine, the pack and the platform in the key and fails the start with that message, and
	/// that no problem is written when the engine reads the format of the pack (TextExtract, or a third party that reads it), when the vendor ships a variant in the format of the engine, or when the engine lists the platform itself.
	/// </summary>
	/// <param name="engine">The engine that the vendor verb is called under: <c>textextract</c>, or the format that the engine of the third party reads.</param>
	/// <param name="shipsEngineFormat">Whether the vendor ships a variant in the format of the engine of the third party.</param>
	/// <param name="listsPlatform">Whether the engine of the third party lists the platform.</param>
	/// <param name="problem">Whether the unreadable pack is a problem.</param>
	[Theory]
	[InlineData("textextract", false, false, false)]
	[InlineData("acme-format", false, false, true)]
	[InlineData("acme-format", true, false, false)]
	[InlineData("acme-format", false, true, false)]
	[InlineData("acme-format,textextract", false, false, false)]
	public void AVendorPackUnderAnEngine_IsAProblemOnlyWhenTheEngineReadsNoFormatOfItAndHasNoContentOfItsOwn(string engine, bool shipsEngineFormat, bool listsPlatform, bool problem)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(engine);
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		_ = engine == "textextract"
			? builder.UseTextExtractTemplates(templates => templates.AddAcmeVendorTemplates(shipsEngineFormat))
			: builder.UseSelectingEngineTemplates(ACME_FORMAT, engine.Split(','), listsPlatform ? [VENDOR_PLATFORM] : [], templates => templates.AddAcmeVendorTemplates(shipsEngineFormat));

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		FeatureFinding[] findings = Findings(provider, "template-pack");
		if (problem)
		{
			Assert.Equal(new FeatureFinding("template-pack", "acme-vendor.acme-format.acme_os", null, FeatureSeverity.Problem, UNREADABLE_TEXT, CORE_OWNER), Assert.Single(findings));
			Assert.Equal(["NetTiller feature problem on the seam 'template-pack' (key 'acme-vendor.acme-format.acme_os'): " + UNREADABLE_TEXT], failure?.Failures);
		}
		else
		{
			Assert.Empty(findings);
			Assert.Null(failure);
		}
	}

	/// <summary>
	/// Pins a documented default on the real engine: one engine that holds two readable packs for one platform is NOT a problem (nothing is written, the validation of the options passes), and the first pack that has an entry for the command answers it.
	/// </summary>
	[Fact]
	public void TwoReadablePacksOfOneEngineOnOnePlatform_IsADocumentedDefault_NotAProblem_AndTheFirstPackAnswers()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(
			static templates => templates
				.AddPack(TEXT_ENGINE_OWNER, Pack("first-pack", LabelledSource("first", PLATFORM, PACK_COMMAND), PLATFORM))
				.AddPack(TEXT_ENGINE_OWNER, Pack("second-pack", LabelledSource("second", PLATFORM, PACK_COMMAND), PLATFORM)));

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Null(failure);
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().Findings);
		Assert.Equal("textextract:first", AnswerOf(provider.GetRequiredService<ICliOutputParser>().TryParse(PLATFORM, PACK_COMMAND, "x\n", cancellationToken: TestContext.Current.CancellationToken)));
	}
}
