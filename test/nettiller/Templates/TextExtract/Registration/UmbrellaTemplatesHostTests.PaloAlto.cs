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
	/// Verifies, with the real engine, that the umbrella beside an engine of a third party that holds a pack for the platform of the PaloAlto package is information and not a problem, that the host starts, and that the engine that holds the pack
	/// answers a PAN-OS command, in either order of registration: the pack of the PaloAlto package is a pack of the group as the pack of the MikroTik package is.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheUmbrellaOnTextExtractAndAPackOfAnotherEngine_ForPaloAlto_AreInformationAndTheEngineThatHoldsThePackAnswers(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static templates => templates.AddDefaultTemplates()), static builder => UseEngineWithAPack(builder, PALOALTO));

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Null(failure);
		Assert.Equal(new FeatureFinding("template-engine", PALOALTO, null, FeatureSeverity.Information, INFORMATION_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
		Assert.Equal("engine", FieldAnswerOf(SystemInfo(provider), "hostname"));
	}

	/// <summary>
	/// Verifies, as the contrast of the row above, that the verb of the PaloAlto package by name beside the same engine of a third party is a problem that names the platform and fails the start, in either order.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheVendorVerbOnTextExtractAndAPackOfAnotherEngine_ForPaloAlto_AreAProblemThatFailsTheStart(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static templates => templates.AddPaloAltoTemplates()), static builder => UseEngineWithAPack(builder, PALOALTO));

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["NetTiller feature problem on the seam 'template-engine' (key 'paloalto_panos'): " + CLASH_TEXT], failure?.Failures);
		Assert.Equal(new FeatureFinding("template-engine", PALOALTO, null, FeatureSeverity.Problem, CLASH_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that adds the pack of the PaloAlto package serves the templates of that package and no other: a host that adds it parses the output of a PAN-OS command and gets no template for a MikroTik command, and
	/// the other way round for the verb of the MikroTik package.
	/// </summary>
	[Fact]
	public void AddPaloAltoTemplates_OnTheRealEngine_ServesTheTemplatesOfThePackageOnly()
	{
		// Arrange
		ServiceCollection onlyPaloAlto = Host(static templates => templates.AddPaloAltoTemplates());
		ServiceCollection onlyMikroTik = Host(static templates => templates.AddMikroTikTemplates());

		// Act
		using ServiceProvider paloAltoProvider = onlyPaloAlto.BuildServiceProvider();
		using ServiceProvider mikroTikProvider = onlyMikroTik.BuildServiceProvider();

		// Assert
		Assert.Equal("textextract:lab-fw", FieldAnswerOf(SystemInfo(paloAltoProvider), "hostname"));
		Assert.Equal(ParseStatus.TemplateNotFound, Identity(paloAltoProvider).Status);
		Assert.Empty(Findings(paloAltoProvider));
		Assert.Equal(ParseStatus.TemplateNotFound, SystemInfo(mikroTikProvider).Status);
		Assert.Equal(ParseStatus.Parsed, Identity(mikroTikProvider).Status);
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes the pack of the PaloAlto package removes it: nothing is served for the platform afterwards.
	/// </summary>
	[Fact]
	public void RemovePaloAltoTemplates_AfterTheAdd_LeavesNoTemplateForThePlatform()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddPaloAltoTemplates().RemovePaloAltoTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = SystemInfo(provider);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that replaces one template of the PaloAlto package replaces it for the platform: the record that the host gets has the field of the new template and not the fields of the template of the package.
	/// </summary>
	[Fact]
	public void UpdatePaloAltoTemplate_OnTheRealEngine_ReplacesTheTemplateOfThePackage()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddPaloAltoTemplates().UpdatePaloAltoTemplate(SYSTEM_INFO_TEMPLATE, UPDATED_PALOALTO_TEMPLATE));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = SystemInfo(provider);

		// Assert
		Assert.Equal("textextract:lab-fw", FieldAnswerOf(outcome, "firewall"));
		Assert.DoesNotContain("hostname", Assert.Single(outcome.Records).Values.Keys);
		Assert.Empty(Findings(provider));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes one template of the PaloAlto package removes that template and no other: the command of the removed template has no template, and the command of another template of the pack is still
	/// read by its own template.
	/// </summary>
	[Fact]
	public void RemovePaloAltoTemplate_OnTheRealEngine_RemovesThatTemplateOnly()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddPaloAltoTemplates().RemovePaloAltoTemplate(SYSTEM_INFO_TEMPLATE));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome removed = SystemInfo(provider);
		ParseOutcome other = provider.GetRequiredService<ICliOutputParser>().TryParse(PALOALTO, "show jobs all", "\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, removed.Status);
		Assert.NotEqual(ParseStatus.TemplateNotFound, other.Status);
	}

	/// <summary>
	/// Verifies that a host that only selects TextExtract, with no templates added, gets no template for a PAN-OS command, because the bundle of the engine does not hold the templates of the platform.
	/// </summary>
	[Fact]
	public void AHostThatOnlySelectsTextExtract_GetsNoTemplateForPaloAlto()
	{
		// Arrange
		ServiceCollection services = Host(static _ => { });

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = SystemInfo(provider);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
	}

	/// <summary>
	/// Verifies that the pack of the PaloAlto package is served only while a driver for its platform is registered: with the driver of the package removed from the drivers, the same host gets no template for the PAN-OS command, and with the driver it
	/// does.
	/// </summary>
	/// <param name="withDriver">Whether the driver of the PaloAlto package is registered.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void ThePackIsServedOnlyWhileThePaloAltoDriverIsRegistered(bool withDriver)
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		if (!withDriver)
		{
			_ = builder.ConfigureDrivers(static drivers => drivers.RemovePaloAltoDriver());
		}

		_ = builder.UseTextExtractTemplates(static templates => templates.AddPaloAltoTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = SystemInfo(provider);

		// Assert
		Assert.Equal(withDriver ? ParseStatus.Parsed : ParseStatus.TemplateNotFound, outcome.Status);
	}
}
