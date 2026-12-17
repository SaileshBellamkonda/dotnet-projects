// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0001 // The tests call the verbs of the experimental Huawei package.

using GoldBull.NetTiller.Templates.TextExtract.Parsing;
using GoldBull.NetTiller.Templates.TextExtract.Providers;
using static GoldBull.NetTiller.Templates.TextExtract.Providers.PackSamples;
using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;
using static GoldBull.NetTiller.Templates.TextExtract.Registration.SelectingTemplateEngine;

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

public sealed partial class UmbrellaTemplatesHostTests
{
	/// <summary>
	/// Verifies, with the real engine, that the umbrella beside an engine of a third party that holds a pack for the platform of the MikroTik package is information and not a problem, that the host starts, and that the engine that holds the pack
	/// answers a MikroTik command, in either order of registration.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheUmbrellaOnTextExtractAndAPackOfAnotherEngine_AreInformationAndTheEngineThatHoldsThePackAnswers(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static templates => templates.AddDefaultTemplates()), UseEngineWithAPack);

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Null(failure);
		Assert.Equal(new FeatureFinding("template-engine", MIKROTIK, null, FeatureSeverity.Information, INFORMATION_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
		Assert.Equal("engine", AnswerOf(Identity(provider)));
	}

	/// <summary>
	/// Verifies, as the contrast of the row above, that the verb of the MikroTik package by name beside the same engine of a third party is a problem that names the platform and fails the start, in either order: the mark is what makes the umbrella
	/// differ from the verb of the vendor.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheVendorVerbOnTextExtractAndAPackOfAnotherEngine_AreAProblemThatFailsTheStart(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static templates => templates.AddMikroTikTemplates()), UseEngineWithAPack);

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["NetTiller feature problem on the seam 'template-engine' (key 'mikrotik_routeros'): " + CLASH_TEXT], failure?.Failures);
		Assert.Equal(new FeatureFinding("template-engine", MIKROTIK, null, FeatureSeverity.Problem, CLASH_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
	}

	/// <summary>
	/// Verifies, with the real engine, that the umbrella beside the own content of another engine (it lists the platform and holds no pack) is information, that the host starts, and that the engine that was registered later answers.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the other engine.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheUmbrellaOnTextExtractAndTheOwnContentOfAnotherEngine_AreInformationAndTheLaterEngineAnswers(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static templates => templates.AddDefaultTemplates()), UseEngineOwnContent);

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Null(failure);
		Assert.Equal(new FeatureFinding("template-engine", MIKROTIK, null, FeatureSeverity.Information, INFORMATION_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
		Assert.Equal(textExtractFirst ? "engine" : "textextract:name=lab-router", AnswerOf(Identity(provider)));
	}

	/// <summary>
	/// Verifies that the umbrella on the engine verb of a keyed builder starts without a finding about templates, and that the one parser of the container reads a MikroTik command: the real engine belongs to the whole container, so its scope has no service key and its pack serves every credential domain. A container selects one template engine, so the umbrella on two real TextExtract engines cannot occur; two engines of one container are the real engine and an engine of a third party, which the rows above cover.
	/// </summary>
	[Fact]
	public void TheUmbrellaOnTheEngineVerbOfAKeyedBuilder_ServesTheWholeContainer()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: LAB).UseTextExtractTemplates(static templates => templates.AddDefaultTemplates());

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Null(failure);
		Assert.DoesNotContain(Findings(provider), static finding => finding.Seam is "template-engine" or "template-pack");
		Assert.DoesNotContain(Findings(provider), static finding => finding.Severity == FeatureSeverity.Problem);
		Assert.Equal("textextract:name=lab-router", AnswerOf(Identity(provider)));
	}

	/// <summary>
	/// Verifies that the umbrella added twice in one callback is no clash with itself: one engine is registered, nothing is written, and the templates are served.
	/// </summary>
	[Fact]
	public void TheUmbrellaAddedTwiceInOneCallback_IsNoClashWithItself_AndTheTemplatesAreServed()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddDefaultTemplates().AddDefaultTemplates());

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Null(failure);
		_ = Assert.Single(provider.GetServices<TemplateEngineRegistration>());
		Assert.Empty(Findings(provider));
		Assert.Equal("textextract:name=lab-router", AnswerOf(Identity(provider)));
	}

	/// <summary>
	/// Verifies that a second call of the verb of the engine with the umbrella replaces the first call and writes no claim for the platform: the only finding is the information of the engine that its selection was replaced, and the templates are served.
	/// </summary>
	[Fact]
	public void TheUmbrellaOnASecondCallOfTheEngineVerb_ReplacesTheFirstCall_AndWritesNoClaim()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers()
			.UseTextExtractTemplates(static templates => templates.AddDefaultTemplates())
			.UseTextExtractTemplates(static templates => templates.AddDefaultTemplates());

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Null(failure);
		_ = Assert.Single(provider.GetServices<TemplateEngineRegistration>());
		Assert.DoesNotContain(Findings(provider), static finding => finding.Key == MIKROTIK);
		Assert.DoesNotContain(Findings(provider), static finding => finding.Severity == FeatureSeverity.Problem);
		Assert.Equal("textextract:name=lab-router", AnswerOf(Identity(provider)));
	}

	/// <summary>
	/// Names the first known limit so that a later ruling can flip it: a mark stays after the pack is removed, so a host that removes the group pack and then asks for the pack of the MikroTik package by name on the same engine has that pack counted
	/// with the group, and the host starts with information beside an engine that holds a pack for the platform, where a pack that was asked for by name on both would be a problem. The direction is the safe one.
	/// </summary>
	[Fact]
	public void ARemovedUmbrellaPackAddedAgainByName_IsStillCountedWithTheGroup_AKnownLimit()
	{
		// Arrange
		ServiceCollection services = Chain(
			textExtractFirst: true,
			static builder => builder.UseTextExtractTemplates(static templates => templates.AddDefaultTemplates().RemoveDefaultTemplates().AddMikroTikTemplates()),
			UseEngineWithAPack);

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Null(failure);
		Assert.Equal(new FeatureFinding("template-engine", MIKROTIK, null, FeatureSeverity.Information, INFORMATION_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
		Assert.Equal("engine", AnswerOf(Identity(provider)));
	}

	/// <summary>
	/// Names the second known limit so that a later ruling can flip it: the mark does not know which pack it was made for, so a different pack that the host adds under the id of the pack of the MikroTik package (the engine replaces a pack by its id) is
	/// counted with the group, and the host starts with information beside an engine that holds a pack for the platform. The direction is the safe one.
	/// </summary>
	[Fact]
	public void ADifferentPackUnderTheIdOfTheUmbrellaPack_IsCountedWithTheGroup_AKnownLimit()
	{
		// Arrange
		ServiceCollection services = Chain(
			textExtractFirst: true,
			static builder => builder.UseTextExtractTemplates(static templates => templates
				.AddDefaultTemplates()
				.AddPack("Contoso.Templates", Pack(MikroTikTemplateExtensions.PACK_ID, Source(Catalog((MIKROTIK, IDENTITY_COMMAND, "other_identity")), new Dictionary<string, string> { ["other_identity"] = Identified("other") }), MIKROTIK))),
			UseEngineWithAPack);

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Null(failure);
		Assert.Equal(new FeatureFinding("template-engine", MIKROTIK, null, FeatureSeverity.Information, INFORMATION_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
		Assert.Equal("engine", AnswerOf(Identity(provider)));
	}
}
