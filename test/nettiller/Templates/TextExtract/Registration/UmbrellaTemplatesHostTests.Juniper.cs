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
	/// Verifies, with the real engine, that the umbrella beside an engine of a third party that holds a pack for the platform of the Juniper package is information and not a problem, that the host starts, and that the engine that holds the pack
	/// answers a Junos command, in either order of registration: the pack of the Juniper package is a pack of the group as the packs of the other vendor packages are.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheUmbrellaOnTextExtractAndAPackOfAnotherEngine_ForJuniper_AreInformationAndTheEngineThatHoldsThePackAnswers(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static templates => templates.AddDefaultTemplates()), static builder => UseEngineWithAPack(builder, JUNIPER));

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Null(failure);
		Assert.Equal(new FeatureFinding("template-engine", JUNIPER, null, FeatureSeverity.Information, INFORMATION_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
		Assert.Equal("engine", FieldAnswerOf(Version(provider), "hostname"));
	}

	/// <summary>
	/// Verifies, as the contrast of the row above, that the verb of the Juniper package by name beside the same engine of a third party is a problem that names the platform and fails the start, in either order.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheVendorVerbOnTextExtractAndAPackOfAnotherEngine_ForJuniper_AreAProblemThatFailsTheStart(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static templates => templates.AddJuniperTemplates()), static builder => UseEngineWithAPack(builder, JUNIPER));

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["NetTiller feature problem on the seam 'template-engine' (key 'juniper_junos'): " + CLASH_TEXT], failure?.Failures);
		Assert.Equal(new FeatureFinding("template-engine", JUNIPER, null, FeatureSeverity.Problem, CLASH_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that adds the pack of the Juniper package serves the templates of that package and no other: a host that adds it parses the output of a Junos command and gets no template for a MikroTik or a PAN-OS
	/// command, and the other way round for the verb of the MikroTik package.
	/// </summary>
	[Fact]
	public void AddJuniperTemplates_OnTheRealEngine_ServesTheTemplatesOfThePackageOnly()
	{
		// Arrange
		ServiceCollection onlyJuniper = Host(static templates => templates.AddJuniperTemplates());
		ServiceCollection onlyMikroTik = Host(static templates => templates.AddMikroTikTemplates());

		// Act
		using ServiceProvider juniperProvider = onlyJuniper.BuildServiceProvider();
		using ServiceProvider mikroTikProvider = onlyMikroTik.BuildServiceProvider();

		// Assert
		Assert.Equal("textextract:lab-rtr", FieldAnswerOf(Version(juniperProvider), "hostname"));
		Assert.Equal(ParseStatus.TemplateNotFound, Identity(juniperProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, SystemInfo(juniperProvider).Status);
		Assert.Empty(Findings(juniperProvider));
		Assert.Equal(ParseStatus.TemplateNotFound, Version(mikroTikProvider).Status);
		Assert.Equal(ParseStatus.Parsed, Identity(mikroTikProvider).Status);
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes the pack of the Juniper package removes it: nothing is served for the platform afterwards.
	/// </summary>
	[Fact]
	public void RemoveJuniperTemplates_AfterTheAdd_LeavesNoTemplateForThePlatform()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddJuniperTemplates().RemoveJuniperTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Version(provider);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that replaces one template of the Juniper package replaces it for the platform: the record that the host gets has the field of the new template and not the fields of the template of the package.
	/// </summary>
	[Fact]
	public void UpdateJuniperTemplate_OnTheRealEngine_ReplacesTheTemplateOfThePackage()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddJuniperTemplates().UpdateJuniperTemplate(VERSION_TEMPLATE, UPDATED_JUNIPER_TEMPLATE));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Version(provider);

		// Assert
		Assert.Equal("textextract:lab-rtr", FieldAnswerOf(outcome, "router"));
		Assert.DoesNotContain("hostname", Assert.Single(outcome.Records).Values.Keys);
		Assert.Empty(Findings(provider));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes one template of the Juniper package removes that template and no other: the command of the removed template has no template, and the command of another template of the pack is still
	/// read by its own template.
	/// </summary>
	[Fact]
	public void RemoveJuniperTemplate_OnTheRealEngine_RemovesThatTemplateOnly()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddJuniperTemplates().RemoveJuniperTemplate(VERSION_TEMPLATE));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome removed = Version(provider);
		ParseOutcome other = provider.GetRequiredService<ICliOutputParser>().TryParse(JUNIPER, "show lldp neighbors", "\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, removed.Status);
		Assert.NotEqual(ParseStatus.TemplateNotFound, other.Status);
	}

	/// <summary>
	/// Verifies that a host that only selects TextExtract, with no templates added, gets no template for a Junos command, because the bundle of the engine does not hold the templates of the platform.
	/// </summary>
	[Fact]
	public void AHostThatOnlySelectsTextExtract_GetsNoTemplateForJuniper()
	{
		// Arrange
		ServiceCollection services = Host(static _ => { });

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Version(provider);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
	}

	/// <summary>
	/// Verifies that the pack of the Juniper package is served only while a driver for its platform is registered: with the driver of the package removed from the drivers, the same host gets no template for the Junos command, and with the driver it does.
	/// </summary>
	/// <param name="withDriver">Whether the driver of the Juniper package is registered.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void ThePackIsServedOnlyWhileTheJuniperDriverIsRegistered(bool withDriver)
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		if (!withDriver)
		{
			_ = builder.ConfigureDrivers(static drivers => drivers.RemoveJuniperDriver());
		}

		_ = builder.UseTextExtractTemplates(static templates => templates.AddJuniperTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Version(provider);

		// Assert
		Assert.Equal(withDriver ? ParseStatus.Parsed : ParseStatus.TemplateNotFound, outcome.Status);
	}
}
