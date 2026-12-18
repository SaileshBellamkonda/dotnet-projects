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
	/// Verifies, with the real engine, that the umbrella beside an engine of a third party that holds a pack for one of the three names of the Vyos package is information and not a problem, that the host starts, and that the engine that holds the pack
	/// answers an ARP command for that name, in either order of registration: the pack of the Vyos package is a pack of the group as the packs of the other vendor packages are, whatever the name.
	/// </summary>
	/// <param name="platform">The name of the platform that the engine of the third party holds a pack for.</param>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	[Theory]
	[InlineData(VYOS, true)]
	[InlineData(VYOS, false)]
	[InlineData(VYATTA_VYOS, true)]
	[InlineData(VYATTA_VYOS, false)]
	[InlineData(BROCADE_VYOS, true)]
	[InlineData(BROCADE_VYOS, false)]
	public void TheUmbrellaOnTextExtractAndAPackOfAnotherEngine_ForVyos_AreInformationAndTheEngineThatHoldsThePackAnswers(string platform, bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static templates => templates.AddDefaultTemplates()), builder => UseEngineWithAPack(builder, platform));

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Null(failure);
		Assert.Equal(new FeatureFinding("template-engine", platform, null, FeatureSeverity.Information, INFORMATION_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
		Assert.Equal("engine", FieldAnswerOf(Arp(provider, platform), "ip_address"));
	}

	/// <summary>
	/// Verifies, as the contrast of the row above, that the verb of the Vyos package by name beside the same engine of a third party is a problem that names the platform and fails the start, in either order, for each of the three names.
	/// </summary>
	/// <param name="platform">The name of the platform that the engine of the third party holds a pack for.</param>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	[Theory]
	[InlineData(VYOS, true)]
	[InlineData(VYOS, false)]
	[InlineData(VYATTA_VYOS, true)]
	[InlineData(VYATTA_VYOS, false)]
	[InlineData(BROCADE_VYOS, true)]
	[InlineData(BROCADE_VYOS, false)]
	public void TheVendorVerbOnTextExtractAndAPackOfAnotherEngine_ForVyos_AreAProblemThatFailsTheStart(string platform, bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static templates => templates.AddVyosTemplates()), builder => UseEngineWithAPack(builder, platform));

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["NetTiller feature problem on the seam 'template-engine' (key '" + platform + "'): " + CLASH_TEXT], failure?.Failures);
		Assert.Equal(new FeatureFinding("template-engine", platform, null, FeatureSeverity.Problem, CLASH_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
	}

	/// <summary>
	/// Verifies, with the REAL verb of the Vyos package, the rule that a pack under an engine is a problem only when the engine reads no format of the pack and has no content of its own for the platform: the pack of the package, which is written in the format of TextExtract and serves three names, is added under an engine of a third party that reads only its own
	/// format (one problem for each of the three names, which fails the start), and is no problem under TextExtract, under an engine that reads both formats, or under an engine that lists the three names itself.
	/// </summary>
	/// <param name="engine">The engine that the verb is called under: <c>textextract</c>, or the formats that the engine of the third party reads.</param>
	/// <param name="listsPlatforms">Whether the engine of the third party lists the three names.</param>
	/// <param name="problem">Whether the pack is a problem under the engine.</param>
	[Theory]
	[InlineData("textextract", false, false)]
	[InlineData("acme-format", false, true)]
	[InlineData("acme-format", true, false)]
	[InlineData("acme-format,textextract", false, false)]
	public void TheRealVyosVerbUnderAnEngine_IsAProblemOnlyWhenTheEngineReadsNoFormatOfItAndHasNoContentOfItsOwn(string engine, bool listsPlatforms, bool problem)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(engine);
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		_ = engine == "textextract"
			? builder.UseTextExtractTemplates(static templates => templates.AddVyosTemplates())
			: builder.UseSelectingEngineTemplates(ACME_FORMAT, engine.Split(','), listsPlatforms ? [VYOS, VYATTA_VYOS, BROCADE_VYOS] : [], static templates => templates.AddVyosTemplates());

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		string[] keys = [.. Findings(provider).Where(static finding => finding.Seam == "template-pack").Select(static finding => finding.Key).Order(StringComparer.Ordinal)];
		if (problem)
		{
			Assert.Equal(["vyos-templates.acme-format.brocade_vyos", "vyos-templates.acme-format.vyatta_vyos", "vyos-templates.acme-format.vyos"], keys);
			Assert.All(Findings(provider).Where(static finding => finding.Seam == "template-pack"), static finding => Assert.Equal(new FeatureFinding("template-pack", finding.Key, null, FeatureSeverity.Problem, UNREADABLE_TEXT, CORE_OWNER), finding));
			Assert.Equal(3, failure?.Failures.Count());
		}
		else
		{
			Assert.Empty(keys);
			Assert.Null(failure);
		}
	}

	/// <summary>
	/// Verifies, with the chain of verbs and the real verb, that <c>UseTextExtractTemplates</c> and an engine of a third party that reads only its own format and is given the pack of the Vyos package are a start-up problem in either order, and that the problem names the engine, the pack and the platform, once for each of the three names, so a host learns that nothing is served for any of them.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheOwnersChain_WithTheRealVyosVerbOnAnEngineThatCannotReadTheFormat_IsAStartUpProblem(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static _ => { }), static builder => builder.UseSelectingEngineTemplates(ACME_FORMAT, [ACME_FORMAT], [], static templates => templates.AddVyosTemplates()));

		// Act
		OptionsValidationException? failure = StartFailure(services);

		// Assert
		string[] expected =
		[
			"NetTiller feature problem on the seam 'template-pack' (key 'vyos-templates.acme-format.brocade_vyos'): " + UNREADABLE_TEXT,
			"NetTiller feature problem on the seam 'template-pack' (key 'vyos-templates.acme-format.vyatta_vyos'): " + UNREADABLE_TEXT,
			"NetTiller feature problem on the seam 'template-pack' (key 'vyos-templates.acme-format.vyos'): " + UNREADABLE_TEXT,
		];
		Assert.NotNull(failure);
		string[] actual = [.. failure.Failures.Order(StringComparer.Ordinal)];
		Assert.Equal(expected, actual);
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that adds the pack of the Vyos package serves the templates of that package and no other, under each of its three names: a host that adds it parses the output of an ARP command under all three, and gets no template for a MikroTik, a PAN-OS, a Junos, a FortiOS, a VRP or a Proxmox command, and the other way round for the verb of the MikroTik package.
	/// </summary>
	[Fact]
	public void AddVyosTemplates_OnTheRealEngine_ServesTheTemplatesOfThePackageOnly()
	{
		// Arrange
		ServiceCollection onlyVyos = Host(static templates => templates.AddVyosTemplates());
		ServiceCollection onlyMikroTik = Host(static templates => templates.AddMikroTikTemplates());

		// Act
		using ServiceProvider vyosProvider = onlyVyos.BuildServiceProvider();
		using ServiceProvider mikroTikProvider = onlyMikroTik.BuildServiceProvider();

		// Assert
		Assert.Equal("textextract:10.0.0.1", FieldAnswerOf(Arp(vyosProvider, VYOS), "ip_address"));
		Assert.Equal("textextract:10.0.0.1", FieldAnswerOf(Arp(vyosProvider, VYATTA_VYOS), "ip_address"));
		Assert.Equal("textextract:10.0.0.1", FieldAnswerOf(Arp(vyosProvider, BROCADE_VYOS), "ip_address"));
		Assert.Equal(ParseStatus.TemplateNotFound, Identity(vyosProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, SystemInfo(vyosProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, Version(vyosProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, Status(vyosProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, Vrp(vyosProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, Pve(vyosProvider).Status);
		Assert.Empty(Findings(vyosProvider));
		Assert.Equal(ParseStatus.TemplateNotFound, Arp(mikroTikProvider, VYOS).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, Arp(mikroTikProvider, VYATTA_VYOS).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, Arp(mikroTikProvider, BROCADE_VYOS).Status);
		Assert.Equal(ParseStatus.Parsed, Identity(mikroTikProvider).Status);
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes the pack of the Vyos package removes it for all three names: nothing is served for any of them afterwards.
	/// </summary>
	/// <param name="platform">The name of the platform.</param>
	[Theory]
	[InlineData(VYOS)]
	[InlineData(VYATTA_VYOS)]
	[InlineData(BROCADE_VYOS)]
	public void RemoveVyosTemplates_AfterTheAdd_LeavesNoTemplateForThePlatform(string platform)
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddVyosTemplates().RemoveVyosTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Arp(provider, platform);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that replaces one template of the Vyos package replaces it by the name of the template, so that all three names of the platform are served by the new template: the record that the host gets has the field of the new template and not the fields of the template of the package.
	/// </summary>
	/// <param name="platform">The name of the platform.</param>
	[Theory]
	[InlineData(VYOS)]
	[InlineData(VYATTA_VYOS)]
	[InlineData(BROCADE_VYOS)]
	public void UpdateVyosTemplate_OnTheRealEngine_ReplacesTheTemplateOfThePackageForEveryName(string platform)
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddVyosTemplates().UpdateVyosTemplate(VYOS_TEMPLATE, UPDATED_VYOS_TEMPLATE));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Arp(provider, platform);

		// Assert
		Assert.Equal("textextract:10.0.0.1", FieldAnswerOf(outcome, "address"));
		Assert.DoesNotContain("ip_address", Assert.Single(outcome.Records).Values.Keys);
		Assert.Empty(Findings(provider));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes one template of the Vyos package removes that template and no other, for all three names: the command of the removed template has no template, and the command of another template of the pack is still read by its own template.
	/// </summary>
	/// <param name="platform">The name of the platform.</param>
	[Theory]
	[InlineData(VYOS)]
	[InlineData(VYATTA_VYOS)]
	[InlineData(BROCADE_VYOS)]
	public void RemoveVyosTemplate_OnTheRealEngine_RemovesThatTemplateOnly(string platform)
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddVyosTemplates().RemoveVyosTemplate(VYOS_TEMPLATE));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome removed = Arp(provider, platform);
		ParseOutcome other = provider.GetRequiredService<ICliOutputParser>().TryParse(platform, "show ip bgp summary", "\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, removed.Status);
		Assert.NotEqual(ParseStatus.TemplateNotFound, other.Status);
	}

	/// <summary>
	/// Verifies that a host that only selects TextExtract, with no templates added, gets no template for an ARP command under any of the three names of the platform of the Vyos package, because the bundle of the engine does not hold the templates of the platform.
	/// </summary>
	/// <param name="platform">The name of the platform.</param>
	[Theory]
	[InlineData(VYOS)]
	[InlineData(VYATTA_VYOS)]
	[InlineData(BROCADE_VYOS)]
	public void AHostThatOnlySelectsTextExtract_GetsNoTemplateForVyos(string platform)
	{
		// Arrange
		ServiceCollection services = Host(static _ => { });

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Arp(provider, platform);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
	}

	/// <summary>
	/// Verifies, with the real pack, the filter that the engine applies when it reads: the templates of the three names of the Vyos package are served only while a registered driver lists them, so that with the driver of the Vyos package registered the pack answers under all three names, and with that driver removed, by the verb of the package or by the group of the driver, nothing lists any of the names and none is served (the removal of the one driver takes the aliases with it). The bundle of the engine, which is asked too, holds no template for the platform.
	/// </summary>
	/// <param name="removal">The removal that is applied to the drivers, <c>RemoveVyosDriver</c> for the verb of the package, <c>RemoveGroup</c> for the group <c>Vyos</c>, or <c>none</c>.</param>
	/// <param name="platform">The name of the platform that is parsed.</param>
	/// <param name="served">Whether the template of the pack answers.</param>
	[Theory]
	[InlineData("none", VYOS, true)]
	[InlineData("none", VYATTA_VYOS, true)]
	[InlineData("none", BROCADE_VYOS, true)]
	[InlineData("RemoveVyosDriver", VYOS, false)]
	[InlineData("RemoveVyosDriver", VYATTA_VYOS, false)]
	[InlineData("RemoveVyosDriver", BROCADE_VYOS, false)]
	[InlineData("RemoveGroup", VYOS, false)]
	[InlineData("RemoveGroup", VYATTA_VYOS, false)]
	[InlineData("RemoveGroup", BROCADE_VYOS, false)]
	public void ThePackIsServedOnlyWhileTheVyosDriverIsRegistered(string removal, string platform, bool served)
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		switch (removal)
		{
			case "RemoveVyosDriver":
				_ = builder.ConfigureDrivers(static drivers => drivers.RemoveVyosDriver());
				break;
			case "RemoveGroup":
				_ = builder.ConfigureDrivers(static drivers => drivers.RemoveGroup("Vyos"));
				break;
			default:
				Assert.Equal("none", removal);
				break;
		}

		_ = builder.UseTextExtractTemplates(static templates => templates.AddVyosTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Arp(provider, platform);

		// Assert
		if (served)
		{
			Assert.Equal("textextract:10.0.0.1", FieldAnswerOf(outcome, "ip_address"));
		}
		else
		{
			Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
			Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
		}
	}

	/// <summary>
	/// Verifies that the pack of the Vyos package is not served to a host that registers no Vyos driver at all: the host has the built-in drivers and no default drivers, and adds the pack, and the templates are not served under any of the three names, because no driver lists them.
	/// </summary>
	/// <param name="platform">The name of the platform.</param>
	[Theory]
	[InlineData(VYOS)]
	[InlineData(VYATTA_VYOS)]
	[InlineData(BROCADE_VYOS)]
	public void ThePackIsNotServedToAHostThatNeverRegisteredTheVyosDriver(string platform)
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller().UseTextExtractTemplates(static templates => templates.AddVyosTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Arp(provider, platform);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
	}
}
