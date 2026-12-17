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
	/// Verifies, with the real engine, that the umbrella beside an engine of a third party that holds a pack for the platform of the Arista package is information and not a problem, that the host starts, and that the engine that holds the pack
	/// answers an EOS command, in either order of registration: the pack of the Arista package is a pack of the group as the packs of the other vendor packages are.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheUmbrellaOnTextExtractAndAPackOfAnotherEngine_ForArista_AreInformationAndTheEngineThatHoldsThePackAnswers(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static templates => templates.AddDefaultTemplates()), static builder => UseEngineWithAPack(builder, ARISTA));

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Null(failure);
		Assert.Equal(new FeatureFinding("template-engine", ARISTA, null, FeatureSeverity.Information, INFORMATION_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
		Assert.Equal("engine", FieldAnswerOf(Eos(provider), "hostname"));
	}

	/// <summary>
	/// Verifies, as the contrast of the row above, that the verb of the Arista package by name beside the same engine of a third party is a problem that names the platform and fails the start, in either order.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheVendorVerbOnTextExtractAndAPackOfAnotherEngine_ForArista_AreAProblemThatFailsTheStart(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static templates => templates.AddAristaTemplates()), static builder => UseEngineWithAPack(builder, ARISTA));

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["NetTiller feature problem on the seam 'template-engine' (key 'arista_eos'): " + CLASH_TEXT], failure?.Failures);
		Assert.Equal(new FeatureFinding("template-engine", ARISTA, null, FeatureSeverity.Problem, CLASH_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that adds the pack of the Arista package serves the templates of that package and no other: a host that adds it parses the output of an EOS command and gets no template for a MikroTik, a PAN-OS,
	/// a Junos, a FortiOS or a VRP command, and the other way round for the verb of the MikroTik package.
	/// </summary>
	[Fact]
	public void AddAristaTemplates_OnTheRealEngine_ServesTheTemplatesOfThePackageOnly()
	{
		// Arrange
		ServiceCollection onlyArista = Host(static templates => templates.AddAristaTemplates());
		ServiceCollection onlyMikroTik = Host(static templates => templates.AddMikroTikTemplates());

		// Act
		using ServiceProvider aristaProvider = onlyArista.BuildServiceProvider();
		using ServiceProvider mikroTikProvider = onlyMikroTik.BuildServiceProvider();

		// Assert
		Assert.Equal("textextract:lab-sw", FieldAnswerOf(Eos(aristaProvider), "hostname"));
		Assert.Equal(ParseStatus.TemplateNotFound, Identity(aristaProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, SystemInfo(aristaProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, Version(aristaProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, Status(aristaProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, Vrp(aristaProvider).Status);
		Assert.Empty(Findings(aristaProvider));
		Assert.Equal(ParseStatus.TemplateNotFound, Eos(mikroTikProvider).Status);
		Assert.Equal(ParseStatus.Parsed, Identity(mikroTikProvider).Status);
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes the pack of the Arista package removes it: nothing is served for the platform afterwards.
	/// </summary>
	[Fact]
	public void RemoveAristaTemplates_AfterTheAdd_LeavesNoTemplateForThePlatform()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddAristaTemplates().RemoveAristaTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Eos(provider);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that replaces one template of the Arista package replaces it for the platform: the record that the host gets has the field of the new template and not the fields of the template of the package.
	/// </summary>
	[Fact]
	public void UpdateAristaTemplate_OnTheRealEngine_ReplacesTheTemplateOfThePackage()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddAristaTemplates().UpdateAristaTemplate(EOS_TEMPLATE, UPDATED_ARISTA_TEMPLATE));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Eos(provider);

		// Assert
		Assert.Equal("textextract:lab-sw", FieldAnswerOf(outcome, "switch"));
		Assert.DoesNotContain("hostname", Assert.Single(outcome.Records).Values.Keys);
		Assert.Empty(Findings(provider));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes one template of the Arista package removes that template and no other: the command of the removed template has no template, and the command of another template of the pack is still
	/// read by its own template.
	/// </summary>
	[Fact]
	public void RemoveAristaTemplate_OnTheRealEngine_RemovesThatTemplateOnly()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddAristaTemplates().RemoveAristaTemplate(EOS_TEMPLATE));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome removed = Eos(provider);
		ParseOutcome other = provider.GetRequiredService<ICliOutputParser>().TryParse(ARISTA, "show vlan", "\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, removed.Status);
		Assert.NotEqual(ParseStatus.TemplateNotFound, other.Status);
	}

	/// <summary>
	/// Verifies that a host that only selects TextExtract, with no templates added, gets no template for an EOS command, because the bundle of the engine does not hold the templates of the platform.
	/// </summary>
	[Fact]
	public void AHostThatOnlySelectsTextExtract_GetsNoTemplateForArista()
	{
		// Arrange
		ServiceCollection services = Host(static _ => { });

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Eos(provider);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
	}

	/// <summary>
	/// Verifies, with the real pack, the filter that the engine applies when it reads: the templates of the platform <c>arista_eos</c> are served only while a registered driver lists that platform. The driver of Arista lists it as its own platform, so with
	/// the driver the pack is served, and with the driver removed (the verb of the package) nothing lists the platform and the pack is not served. The bundle of the engine, which is asked too, holds no template for the platform.
	/// </summary>
	/// <param name="removeDriver">Whether the removal verb of the Arista package is applied to the drivers.</param>
	/// <param name="served">Whether the template of the pack answers.</param>
	[Theory]
	[InlineData(false, true)]
	[InlineData(true, false)]
	public void ThePackIsServedOnlyWhileADriverThatListsItsPlatformIsRegistered_ForArista(bool removeDriver, bool served)
	{
		// Arrange
		using ServiceProvider provider = HostWithAristaPackAfter(removeDriver);

		// Act
		ParseOutcome outcome = Eos(provider);

		// Assert
		if (served)
		{
			Assert.Equal("textextract:lab-sw", FieldAnswerOf(outcome, "hostname"));
		}
		else
		{
			Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
			Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
		}
	}

	/// <summary>
	/// Verifies what the removal verb of the Arista package leaves in the driver registry of a host, so that the rows of the filter above stand on a known state: the driver of Arista is registered under its key until the verb is applied, and then it is not.
	/// </summary>
	/// <param name="removeDriver">Whether the removal verb is applied.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void TheAristaRemovalVerb_LeavesTheDriverThatItsNameSays(bool removeDriver)
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		if (removeDriver)
		{
			_ = builder.ConfigureDrivers(static drivers => drivers.RemoveAristaDriver());
		}

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Assert
		Assert.Equal(!removeDriver, registry.IsSupported(ARISTA));
	}

	/// <summary>
	/// Verifies the list of template platforms of the driver of Arista, which the filter above stands on: the platform of its own and no other, so the pack is reached for the device type <c>arista_eos</c> only.
	/// </summary>
	[Fact]
	public void TheTemplatePlatformsOfTheAristaDriver_AreItsOwnPlatformOnly()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers();

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		string[] platforms = [.. provider.GetRequiredService<DeviceDriverRegistry>().Resolve(ARISTA).GetTemplatePlatforms(ARISTA)];

		// Assert
		Assert.Equal(["arista_eos"], platforms);
	}
}
