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
	/// Verifies, with the real engine, that the umbrella beside an engine of a third party that holds a pack for the platform of the Huawei package has nothing to report, since the umbrella adds no pack of that experimental package, that the host starts, and that the engine that holds the pack
	/// answers a VRP command, in either order of registration.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheUmbrellaOnTextExtractAndAPackOfAnotherEngine_ForHuawei_HaveNoFindingAndTheEngineThatHoldsThePackAnswers(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static templates => templates.AddDefaultTemplates()), static builder => UseEngineWithAPack(builder, HUAWEI));

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Null(failure);
		Assert.Empty(Findings(provider));
		Assert.Equal("engine", FieldAnswerOf(Vrp(provider), "vrp_version"));
	}

	/// <summary>
	/// Verifies, as the contrast of the row above, that the verb of the Huawei package by name beside the same engine of a third party is a problem that names the platform and fails the start, in either order.
	/// </summary>
	/// <param name="textExtractFirst">Whether TextExtract is registered before the engine of the third party.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheVendorVerbOnTextExtractAndAPackOfAnotherEngine_ForHuawei_AreAProblemThatFailsTheStart(bool textExtractFirst)
	{
		// Arrange
		ServiceCollection services = Chain(textExtractFirst, static builder => builder.UseTextExtractTemplates(static templates => templates.AddHuaweiTemplates()), static builder => UseEngineWithAPack(builder, HUAWEI));

		// Act
		OptionsValidationException? failure = StartFailure(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["NetTiller feature problem on the seam 'template-engine' (key 'huawei_vrp'): " + CLASH_TEXT], failure?.Failures);
		Assert.Equal(new FeatureFinding("template-engine", HUAWEI, null, FeatureSeverity.Problem, CLASH_TEXT, CORE_OWNER), Assert.Single(Findings(provider)));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that adds the pack of the Huawei package serves the templates of that package and no other: a host that adds it parses the output of a VRP command and gets no template for a MikroTik, a PAN-OS,
	/// a Junos or a FortiOS command, and the other way round for the verb of the MikroTik package.
	/// </summary>
	[Fact]
	public void AddHuaweiTemplates_OnTheRealEngine_ServesTheTemplatesOfThePackageOnly()
	{
		// Arrange
		ServiceCollection onlyHuawei = Host(static templates => templates.AddHuaweiTemplates());
		ServiceCollection onlyMikroTik = Host(static templates => templates.AddMikroTikTemplates());

		// Act
		using ServiceProvider huaweiProvider = onlyHuawei.BuildServiceProvider();
		using ServiceProvider mikroTikProvider = onlyMikroTik.BuildServiceProvider();

		// Assert
		Assert.Equal("textextract:8.180", FieldAnswerOf(Vrp(huaweiProvider), "vrp_version"));
		Assert.Equal(ParseStatus.TemplateNotFound, Identity(huaweiProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, SystemInfo(huaweiProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, Version(huaweiProvider).Status);
		Assert.Equal(ParseStatus.TemplateNotFound, Status(huaweiProvider).Status);
		Assert.Empty(Findings(huaweiProvider));
		Assert.Equal(ParseStatus.TemplateNotFound, Vrp(mikroTikProvider).Status);
		Assert.Equal(ParseStatus.Parsed, Identity(mikroTikProvider).Status);
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes the pack of the Huawei package removes it: nothing is served for the platform afterwards.
	/// </summary>
	[Fact]
	public void RemoveHuaweiTemplates_AfterTheAdd_LeavesNoTemplateForThePlatform()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddHuaweiTemplates().RemoveHuaweiTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Vrp(provider);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that replaces one template of the Huawei package replaces it for the platform: the record that the host gets has the field of the new template and not the fields of the template of the package.
	/// </summary>
	[Fact]
	public void UpdateHuaweiTemplate_OnTheRealEngine_ReplacesTheTemplateOfThePackage()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddHuaweiTemplates().UpdateHuaweiTemplate(VRP_TEMPLATE, UPDATED_HUAWEI_TEMPLATE));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Vrp(provider);

		// Assert
		Assert.Equal("textextract:8.180", FieldAnswerOf(outcome, "release"));
		Assert.DoesNotContain("vrp_version", Assert.Single(outcome.Records).Values.Keys);
		Assert.Empty(Findings(provider));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes one template of the Huawei package removes that template and no other: the command of the removed template has no template, and the command of another template of the pack is still
	/// read by its own template.
	/// </summary>
	[Fact]
	public void RemoveHuaweiTemplate_OnTheRealEngine_RemovesThatTemplateOnly()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddHuaweiTemplates().RemoveHuaweiTemplate(VRP_TEMPLATE));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome removed = Vrp(provider);
		ParseOutcome other = provider.GetRequiredService<ICliOutputParser>().TryParse(HUAWEI, "display vlan", "\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, removed.Status);
		Assert.NotEqual(ParseStatus.TemplateNotFound, other.Status);
	}

	/// <summary>
	/// Verifies that a host that only selects TextExtract, with no templates added, gets no template for a VRP command, by the plain name of the platform and for every device type of the Huawei drivers, because the
	/// bundle of the engine does not hold the templates of the platform (and the platform of VRPv8, which falls back to it, has none of its own).
	/// </summary>
	/// <param name="deviceType">The device type of a Huawei driver.</param>
	[Theory]
	[InlineData("huawei")]
	[InlineData("huawei_vrp")]
	[InlineData("huawei_vrpv8")]
	public void AHostThatOnlySelectsTextExtract_GetsNoTemplateForHuawei(string deviceType)
	{
		// Arrange
		ServiceCollection services = Host(static _ => { });

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome byPlatform = Vrp(provider);
		ParseOutcome byDeviceType = VrpForDeviceType(provider, deviceType);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, byPlatform.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, byPlatform.Error);
		Assert.Equal(ParseStatus.TemplateNotFound, byDeviceType.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, byDeviceType.Error);
	}

	/// <summary>
	/// Verifies, with the real pack, the filter that the engine applies when it reads, for the plain name of the platform: the templates of the platform <c>huawei_vrp</c> are served only while a registered driver lists that platform. The driver of VRP lists it
	/// as its own platform; the driver of VRPv8 lists it as its fallback only until the driver of VRP is removed, because the drivers scope drops a fallback that names the platform of a driver it removes. So with both drivers the pack is served, with the driver of
	/// VRPv8 removed it is still served through the driver of VRP, with the driver of VRP removed nothing lists the platform and it is not served, and with both removed (the verb of the package that removes the two) it is not served either. The bundle of the engine,
	/// which is asked too, holds no template for the platform.
	/// </summary>
	/// <param name="removal">The removal verb of the Huawei package that is applied to the drivers, or <c>none</c>.</param>
	/// <param name="served">Whether the template of the pack answers.</param>
	[Theory]
	[InlineData("none", true)]
	[InlineData("RemoveHuaweiVrpv8Driver", true)]
	[InlineData("RemoveHuaweiDriver", false)]
	[InlineData("RemoveHuaweiDrivers", false)]
	public void ThePackIsServedOnlyWhileADriverThatListsItsPlatformIsRegistered_ForHuawei(string removal, bool served)
	{
		// Arrange
		using ServiceProvider provider = HostWithHuaweiPackAfter(removal);

		// Act
		ParseOutcome outcome = Vrp(provider);

		// Assert
		if (served)
		{
			Assert.Equal("textextract:8.180", FieldAnswerOf(outcome, "vrp_version"));
		}
		else
		{
			Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
			Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
		}
	}

	/// <summary>
	/// Verifies, with the real pack, who reads the pack of the Huawei package, for each device type of the Huawei drivers as a session asks for it: the device types <c>huawei</c> and <c>huawei_vrp</c> of the driver of VRP ask <c>huawei_vrp</c>, and the device
	/// type <c>huawei_vrpv8</c> of the driver of VRPv8 asks <c>huawei_vrpv8</c> and then falls back to <c>huawei_vrp</c>. With both drivers every device type is served. With the driver of VRPv8 removed the device types of the driver of VRP are still served and
	/// <c>huawei_vrpv8</c> is asked alone, under its own name, and is not. With the driver of VRP removed nothing is served for any device type, because the drivers scope drops the fallback of the driver of VRPv8 that names the platform of the driver it removes
	/// (the removal of a driver takes out what hangs on it), so the driver of VRPv8 that stays lists no platform of the pack. With both removed nothing is served.
	/// </summary>
	/// <param name="removal">The removal verb of the Huawei package that is applied to the drivers, or <c>none</c>.</param>
	/// <param name="deviceType">The device type the output is parsed for.</param>
	/// <param name="served">Whether the template of the pack answers.</param>
	[Theory]
	[InlineData("none", "huawei", true)]
	[InlineData("none", "huawei_vrp", true)]
	[InlineData("none", "huawei_vrpv8", true)]
	[InlineData("RemoveHuaweiVrpv8Driver", "huawei", true)]
	[InlineData("RemoveHuaweiVrpv8Driver", "huawei_vrp", true)]
	[InlineData("RemoveHuaweiVrpv8Driver", "huawei_vrpv8", false)]
	[InlineData("RemoveHuaweiDriver", "huawei", false)]
	[InlineData("RemoveHuaweiDriver", "huawei_vrp", false)]
	[InlineData("RemoveHuaweiDriver", "huawei_vrpv8", false)]
	[InlineData("RemoveHuaweiDrivers", "huawei", false)]
	[InlineData("RemoveHuaweiDrivers", "huawei_vrp", false)]
	[InlineData("RemoveHuaweiDrivers", "huawei_vrpv8", false)]
	public void TheDeviceTypesOfTheHuaweiDrivers_ReachThePackOnlyThroughARegisteredDriverThatListsItsPlatform(string removal, string deviceType, bool served)
	{
		// Arrange
		using ServiceProvider provider = HostWithHuaweiPackAfter(removal);

		// Act
		ParseOutcome outcome = VrpForDeviceType(provider, deviceType);

		// Assert
		if (served)
		{
			Assert.Equal("textextract:8.180", FieldAnswerOf(outcome, "vrp_version"));
		}
		else
		{
			Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
			Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
		}
	}

	/// <summary>
	/// Verifies what the removal verbs of the Huawei package leave in the driver registry of a host, so that the rows of the filter above stand on a known state: the verb for one driver removes that driver (the driver of VRP with its alias) and keeps the
	/// other, and the verb for both removes both.
	/// </summary>
	/// <param name="removal">The removal verb that is applied, or <c>none</c>.</param>
	/// <param name="vrpRegistered">Whether the driver of VRP is left, under <c>huawei</c> and <c>huawei_vrp</c>.</param>
	/// <param name="vrpv8Registered">Whether the driver of VRPv8 is left, under <c>huawei_vrpv8</c>.</param>
	[Theory]
	[InlineData("none", true, true)]
	[InlineData("RemoveHuaweiVrpv8Driver", true, false)]
	[InlineData("RemoveHuaweiDriver", false, true)]
	[InlineData("RemoveHuaweiDrivers", false, false)]
	public void TheHuaweiRemovalVerbs_LeaveTheDriversThatTheirNamesSay(string removal, bool vrpRegistered, bool vrpv8Registered)
	{
		// Arrange
		ServiceCollection services = [];
		ApplyHuaweiRemoval(services.AddNetTillerWithDefaultDrivers(), removal);

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Assert
		Assert.Equal(vrpRegistered, registry.IsSupported("huawei"));
		Assert.Equal(vrpRegistered, registry.IsSupported("huawei_vrp"));
		Assert.Equal(vrpv8Registered, registry.IsSupported("huawei_vrpv8"));
	}

	/// <summary>
	/// Verifies the list of template platforms of the driver of VRPv8, which the filter above stands on: the platform of its own and then the platform of VRP as its fallback; and that the fallback goes with the driver of VRP, because the drivers scope drops a
	/// fallback that names the platform of a driver it removes, so the driver of VRPv8 that stays then lists its own platform only.
	/// </summary>
	/// <param name="removal">The removal verb that is applied, or <c>none</c>.</param>
	/// <param name="expected">The template platforms of the driver of VRPv8, in order, joined with commas.</param>
	[Theory]
	[InlineData("none", "huawei_vrpv8,huawei_vrp")]
	[InlineData("RemoveHuaweiDriver", "huawei_vrpv8")]
	public void TheFallbackOfTheVrpv8Driver_GoesWithTheDriverOfVrp(string removal, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(expected);
		ServiceCollection services = [];
		ApplyHuaweiRemoval(services.AddNetTillerWithDefaultDrivers(), removal);

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		string[] platforms = [.. provider.GetRequiredService<DeviceDriverRegistry>().Resolve("huawei_vrpv8").GetTemplatePlatforms("huawei_vrpv8")];

		// Assert
		Assert.Equal(expected.Split(','), platforms);
	}
}
