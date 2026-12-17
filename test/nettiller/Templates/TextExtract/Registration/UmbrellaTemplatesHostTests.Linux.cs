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
	/// Verifies, with the real engine, that the umbrella beside an engine of a third party that holds a pack for the platform of the Linux package is information and not a problem, that the host starts, and that the engine that holds the pack
	/// answers a Proxmox command, in either order of registration: the pack of the Linux package is a pack of the group as the packs of the other vendor packages are.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheUmbrellaOnTextExtractAndAPackOfAnotherEngine_ForLinux_AreInformationAndTheEngineThatHoldsThePackAnswers(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static templates => templates.AddDefaultTemplates()), static builder => UseEngineWithAPack(builder, LINUX));

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Null(failure);
		Assert.Equal(new FeatureFinding("template-engine", LINUX, null, FeatureSeverity.Information, INFORMATION_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
		Assert.Equal("engine", FieldAnswerOf(Pve(provider), "proxmox_version"));
	}

	/// <summary>
	/// Verifies, as the contrast of the row above, that the verb of the Linux package by name beside the same engine of a third party is a problem that names the platform and fails the start, in either order.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheVendorVerbOnTextExtractAndAPackOfAnotherEngine_ForLinux_AreAProblemThatFailsTheStart(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static templates => templates.AddLinuxTemplates()), static builder => UseEngineWithAPack(builder, LINUX));

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["NetTiller feature problem on the seam 'template-engine' (key 'linux'): " + CLASH_TEXT], failure?.Failures);
		Assert.Equal(new FeatureFinding("template-engine", LINUX, null, FeatureSeverity.Problem, CLASH_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that adds the pack of the Linux package serves the templates of that package and no other: a host that adds it parses the output of a Proxmox command and gets no template for a MikroTik, a PAN-OS,
	/// a Junos, a FortiOS or a VRP command, and the other way round for the verb of the MikroTik package.
	/// </summary>
	[Fact]
	public void AddLinuxTemplates_OnTheRealEngine_ServesTheTemplatesOfThePackageOnly()
	{
		// Arrange
		ServiceCollection onlyLinux = Host(static templates => templates.AddLinuxTemplates());
		ServiceCollection onlyMikroTik = Host(static templates => templates.AddMikroTikTemplates());

		// Act
		using ServiceProvider linuxProvider = onlyLinux.BuildServiceProvider();
		using ServiceProvider mikroTikProvider = onlyMikroTik.BuildServiceProvider();

		// Assert
		Assert.Equal("textextract:7.4-3", FieldAnswerOf(Pve(linuxProvider), "proxmox_version"));
		Assert.Equal(ParseStatus.TemplateNotFound, Identity(linuxProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, SystemInfo(linuxProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, Version(linuxProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, Status(linuxProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, Vrp(linuxProvider).Status);
		Assert.Empty(Findings(linuxProvider));
		Assert.Equal(ParseStatus.TemplateNotFound, Pve(mikroTikProvider).Status);
		Assert.Equal(ParseStatus.Parsed, Identity(mikroTikProvider).Status);
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes the pack of the Linux package removes it: nothing is served for the platform afterwards.
	/// </summary>
	[Fact]
	public void RemoveLinuxTemplates_AfterTheAdd_LeavesNoTemplateForThePlatform()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddLinuxTemplates().RemoveLinuxTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Pve(provider);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that replaces one template of the Linux package replaces it for the platform: the record that the host gets has the field of the new template and not the fields of the template of the package.
	/// </summary>
	[Fact]
	public void UpdateLinuxTemplate_OnTheRealEngine_ReplacesTheTemplateOfThePackage()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddLinuxTemplates().UpdateLinuxTemplate(LINUX_TEMPLATE, UPDATED_LINUX_TEMPLATE));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Pve(provider);

		// Assert
		Assert.Equal("textextract:7.4-3", FieldAnswerOf(outcome, "release"));
		Assert.DoesNotContain("proxmox_version", Assert.Single(outcome.Records).Values.Keys);
		Assert.Empty(Findings(provider));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes one template of the Linux package removes that template and no other: the command of the removed template has no template, and the command of another template of the pack is still
	/// read by its own template.
	/// </summary>
	[Fact]
	public void RemoveLinuxTemplate_OnTheRealEngine_RemovesThatTemplateOnly()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddLinuxTemplates().RemoveLinuxTemplate(LINUX_TEMPLATE));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome removed = Pve(provider);
		ParseOutcome other = provider.GetRequiredService<ICliOutputParser>().TryParse(LINUX, "vzlist", "\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, removed.Status);
		Assert.NotEqual(ParseStatus.TemplateNotFound, other.Status);
	}

	/// <summary>
	/// Verifies that a host that only selects TextExtract, with no templates added, gets no template for a Proxmox command, because the bundle of the engine does not hold the templates of the platform of
	/// the Linux package.
	/// </summary>
	[Fact]
	public void AHostThatOnlySelectsTextExtract_GetsNoTemplateForLinux()
	{
		// Arrange
		ServiceCollection services = Host(static _ => { });

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Pve(provider);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
	}

	/// <summary>
	/// Verifies, with the real pack, the filter that the engine applies when it reads: the templates of the platform <c>linux</c> are served only while a registered driver lists that platform, so that with the driver of the Linux package registered the
	/// pack answers, and with that driver removed, by the verb of the package or by the group of the driver, nothing lists the platform and it is not served. The bundle of the engine, which is asked too, holds no template for the platform.
	/// </summary>
	/// <param name="removal">The removal that is applied to the drivers, <c>RemoveLinuxDriver</c> for the verb of the package, <c>RemoveGroup</c> for the group <c>Linux</c>, or <c>none</c>.</param>
	/// <param name="served">Whether the template of the pack answers.</param>
	[Theory]
	[InlineData("none", true)]
	[InlineData("RemoveLinuxDriver", false)]
	[InlineData("RemoveGroup", false)]
	public void ThePackIsServedOnlyWhileTheLinuxDriverIsRegistered(string removal, bool served)
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		switch (removal)
		{
			case "RemoveLinuxDriver":
				_ = builder.ConfigureDrivers(static drivers => drivers.RemoveLinuxDriver());
				break;
			case "RemoveGroup":
				_ = builder.ConfigureDrivers(static drivers => drivers.RemoveGroup("Linux"));
				break;
			default:
				Assert.Equal("none", removal);
				break;
		}

		_ = builder.UseTextExtractTemplates(static templates => templates.AddLinuxTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Pve(provider);

		// Assert
		if (served)
		{
			Assert.Equal("textextract:7.4-3", FieldAnswerOf(outcome, "proxmox_version"));
		}
		else
		{
			Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
			Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
		}
	}

	/// <summary>
	/// Verifies that the pack of the Linux package is not served to a host that registers no Linux driver at all: the host has the built-in drivers and no default drivers, and adds the pack, and the templates are not served, because no driver lists the platform.
	/// </summary>
	[Fact]
	public void ThePackIsNotServedToAHostThatNeverRegisteredTheLinuxDriver()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller().UseTextExtractTemplates(static templates => templates.AddLinuxTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Pve(provider);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
	}
}
