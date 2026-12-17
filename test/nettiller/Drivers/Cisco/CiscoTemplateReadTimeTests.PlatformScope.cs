// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

public sealed partial class CiscoTemplateReadTimeTests
{
	/// <summary>
	/// Verifies the join between the packs and the drivers with the four packs and the drivers of one key: a pack is served only while a driver that lists its platform is registered, so with no Cisco driver nothing is served, with the driver of one platform that platform
	/// only, and with the four drivers all four.
	/// </summary>
	/// <param name="drivers">The drivers that the host adds: a platform, <c>all</c> or <c>none</c>.</param>
	/// <param name="ios">Whether the IOS output is served.</param>
	/// <param name="xr">Whether the IOS XR output is served.</param>
	/// <param name="nxos">Whether the NX-OS output is served.</param>
	/// <param name="asa">Whether the ASA output is served.</param>
	[Theory]
	[InlineData(NONE, false, false, false, false)]
	[InlineData(IOS, true, false, false, false)]
	[InlineData(XR, false, true, false, false)]
	[InlineData(NXOS, false, false, true, false)]
	[InlineData(ASA, false, false, false, true)]
	[InlineData(ALL, true, true, true, true)]
	public void Parse_WithTheFourPacksAndTheDriversOfOneKey_ServesOnlyThePlatformsOfThoseDrivers(string drivers, bool ios, bool xr, bool nxos, bool asa)
	{
		// Arrange
		using ServiceProvider provider = Host(registered => AddDriversOf(registered, drivers), static templates => templates.AddCiscoTemplates());

		// Assert
		AssertServedPlatforms(provider, ios, xr, nxos, asa);
	}

	/// <summary>
	/// Verifies that a pack serves its own platform only: with the four drivers and the pack of one platform, that platform is served and the other three are not, so the ASA pack never serves IOS and the IOS pack never serves the ASA; with no pack nothing is served.
	/// </summary>
	/// <param name="pack">The pack that the host adds: a platform, <c>all</c> or <c>none</c>.</param>
	/// <param name="ios">Whether the IOS output is served.</param>
	/// <param name="xr">Whether the IOS XR output is served.</param>
	/// <param name="nxos">Whether the NX-OS output is served.</param>
	/// <param name="asa">Whether the ASA output is served.</param>
	[Theory]
	[InlineData(NONE, false, false, false, false)]
	[InlineData(IOS, true, false, false, false)]
	[InlineData(XR, false, true, false, false)]
	[InlineData(NXOS, false, false, true, false)]
	[InlineData(ASA, false, false, false, true)]
	[InlineData(ALL, true, true, true, true)]
	public void Parse_WithTheFourDriversAndThePackOfOneKey_ServesOnlyThePlatformOfThatPack(string pack, bool ios, bool xr, bool nxos, bool asa)
	{
		// Arrange
		using ServiceProvider provider = Host(static drivers => drivers.AddCiscoDrivers(), templates => AddPacksOf(templates, pack));

		// Assert
		AssertServedPlatforms(provider, ios, xr, nxos, asa);
	}

	/// <summary>
	/// Verifies that the remove verb of a platform takes out the pack of that platform and no other: after the four packs were added and one was removed the other three are served, and after the removal of all four nothing is.
	/// </summary>
	/// <param name="removed">The pack that the host removes after adding the four: a platform, <c>all</c> or <c>none</c>.</param>
	/// <param name="ios">Whether the IOS output is served.</param>
	/// <param name="xr">Whether the IOS XR output is served.</param>
	/// <param name="nxos">Whether the NX-OS output is served.</param>
	/// <param name="asa">Whether the ASA output is served.</param>
	[Theory]
	[InlineData(NONE, true, true, true, true)]
	[InlineData(IOS, false, true, true, true)]
	[InlineData(XR, true, false, true, true)]
	[InlineData(NXOS, true, true, false, true)]
	[InlineData(ASA, true, true, true, false)]
	[InlineData(ALL, false, false, false, false)]
	public void Parse_WithTheFourDriversAndTheFourPacksAfterRemovingPacks_ServesTheOthers(string removed, bool ios, bool xr, bool nxos, bool asa)
	{
		// Arrange
		using ServiceProvider provider = Host(static drivers => drivers.AddCiscoDrivers(), templates => RemovePacksOf(templates.AddCiscoTemplates(), removed));

		// Assert
		AssertServedPlatforms(provider, ios, xr, nxos, asa);
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
		Assert.Empty(EngineFindingsOf(provider));
	}

	/// <summary>
	/// Verifies that the pack of the ASA is served only while the driver of the ASA is registered: with the pack and no driver nothing is served for <c>cisco_asa</c>, with the driver the output is parsed, and when the driver is removed again the pack stops being served.
	/// </summary>
	/// <param name="addDriver">Whether the host adds the ASA driver.</param>
	/// <param name="removeDriverAgain">Whether the host then removes the ASA driver.</param>
	/// <param name="served">Whether the ASA output is served.</param>
	[Theory]
	[InlineData(false, false, false)]
	[InlineData(true, false, true)]
	[InlineData(true, true, false)]
	public void Parse_WithTheAsaPack_IsServedOnlyWhileTheAsaDriverIsRegistered(bool addDriver, bool removeDriverAgain, bool served)
	{
		// Arrange
		using ServiceProvider provider = Host(
			drivers =>
			{
				if (addDriver)
				{
					_ = drivers.AddCiscoAsaDriver();
				}

				if (removeDriverAgain)
				{
					_ = drivers.RemoveCiscoAsaDriver();
				}
			},
			static templates => templates.AddCiscoAsaTemplates());

		// Assert
		Assert.Equal(addDriver && !removeDriverAgain, provider.GetRequiredService<DeviceDriverRegistry>().IsSupported("cisco_asa"));
		AssertPlatform(provider, CiscoTemplateSamples.Asa, RecordsIf(served, CiscoTemplateSamples.Asa));
	}

	/// <summary>
	/// Verifies that the device types <c>cisco_xe</c> and <c>cisco_ioswlc</c>, which have no templates of their own, read the templates of IOS while the IOS driver is registered: the template platforms of the driver for each device type are the device type and then
	/// <c>cisco_ios</c>, the engine finds no template for the alias itself, and the structured chain, which asks the platforms as a session does, parses the IOS output to the record of the IOS pack.
	/// </summary>
	/// <param name="deviceType">The device type of the output.</param>
	/// <param name="templatePlatforms">The template platforms of the driver for the device type, in the order they are asked, separated by commas.</param>
	/// <param name="servedByItsOwnName">Whether the parser itself, asked for the platform that the device type is named, serves the output.</param>
	[Theory]
	[InlineData("cisco_ios", "cisco_ios", true)]
	[InlineData("cisco_xe", "cisco_xe,cisco_ios", false)]
	[InlineData("cisco_ioswlc", "cisco_ioswlc,cisco_ios", false)]
	public void Parse_OfAnIosDeviceType_ReadsTheTemplatesOfIosWhileTheIosDriverIsRegistered(string deviceType, string templatePlatforms, bool servedByItsOwnName)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(templatePlatforms);
		using ServiceProvider provider = Host(static drivers => drivers.AddCiscoIosDriver(), static templates => templates.AddCiscoIosTemplates());
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();
		CiscoTemplateSample sample = CiscoTemplateSamples.Ios;

		// Act
		string[] platforms = [.. registry.Resolve(deviceType).GetTemplatePlatforms(deviceType)];
		ParseOutcome ownName = provider.GetRequiredService<ICliOutputParser>().TryParse(deviceType, sample.Command, sample.Output, cancellationToken: TestContext.Current.CancellationToken);
		string[] throughTheChain = ChainRecordsOf(provider, deviceType, sample);

		// Assert
		Assert.True(registry.IsSupported(deviceType));
		Assert.Equal(templatePlatforms.Split(','), platforms);
		Assert.Equal(servedByItsOwnName, ownName.Status == ParseStatus.Parsed);
		Assert.Equal(Flat(sample.Records), throughTheChain);
	}

	/// <summary>
	/// Verifies that the alias device types stop reading the IOS templates when the IOS driver is removed: the device types are not registered any more, and neither the name of the alias nor <c>cisco_ios</c> is served by the pack of IOS.
	/// </summary>
	/// <param name="deviceType">The device type of the output.</param>
	[Theory]
	[InlineData("cisco_ios")]
	[InlineData("cisco_xe")]
	[InlineData("cisco_ioswlc")]
	public void Parse_OfAnIosDeviceType_StopsWhenTheIosDriverIsRemoved(string deviceType)
	{
		// Arrange
		using ServiceProvider provider = Host(static drivers => drivers.AddCiscoIosDriver().RemoveCiscoIosDriver(), static templates => templates.AddCiscoIosTemplates());
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();
		CiscoTemplateSample sample = CiscoTemplateSamples.Ios;

		// Act
		ParseOutcome ownName = parser.TryParse(deviceType, sample.Command, sample.Output, cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome fallback = parser.TryParse("cisco_ios", sample.Command, sample.Output, cancellationToken: TestContext.Current.CancellationToken);
		StructuredParseOutcome throughTheChain = provider.GetRequiredService<StructuredOutputParserChain>().TryParse(deviceType, sample.Command, sample.Output, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.False(provider.GetRequiredService<DeviceDriverRegistry>().IsSupported(deviceType));
		Assert.Equal(ParseStatus.TemplateNotFound, ownName.Status);
		Assert.Equal(ParseStatus.TemplateNotFound, fallback.Status);
		Assert.Equal(StructuredParseStatus.NotFound, throughTheChain.Status);
	}

	/// <summary>
	/// Verifies that the aliases are served by the pack of IOS and by no other: with the IOS driver and only the pack of the ASA, the device types <c>cisco_xe</c> and <c>cisco_ioswlc</c> find no template for the IOS output.
	/// </summary>
	[Fact]
	public void Parse_OfTheAliasDeviceTypes_WithoutThePackOfIos_FindsNoTemplate()
	{
		// Arrange
		using ServiceProvider provider = Host(static drivers => drivers.AddCiscoIosDriver(), static templates => templates.AddCiscoAsaTemplates());
		StructuredOutputParserChain chain = provider.GetRequiredService<StructuredOutputParserChain>();
		CiscoTemplateSample sample = CiscoTemplateSamples.Ios;
		string[] deviceTypes = ["cisco_ios", "cisco_xe", "cisco_ioswlc"];

		// Act
		StructuredParseStatus[] statuses = [.. deviceTypes.Select(deviceType => chain.TryParse(deviceType, sample.Command, sample.Output, cancellationToken: TestContext.Current.CancellationToken).Status)];

		// Assert
		Assert.Equal([StructuredParseStatus.NotFound, StructuredParseStatus.NotFound, StructuredParseStatus.NotFound], statuses);
	}

	/// <summary>
	/// Verifies that the verb that adds the four packs is nothing but the four single verbs: the four single verbs in the opposite order serve the same four platforms, and so does the verb that adds the four packs twice, with nothing in the feature log.
	/// </summary>
	/// <param name="viaTheGroupTwice">Whether the host calls the group verb twice; otherwise it calls the four single verbs in the order ASA, NX-OS, IOS XR, IOS.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AddTheFourPacks_BySingleVerbsInAnyOrderOrTheGroupVerbTwice_ServesTheSameFourPlatforms(bool viaTheGroupTwice)
	{
		// Arrange
		using ServiceProvider provider = Host(
			static drivers => drivers.AddCiscoDrivers(),
			templates =>
			{
				if (viaTheGroupTwice)
				{
					_ = templates.AddCiscoTemplates().AddCiscoTemplates();
				}
				else
				{
					_ = templates.AddCiscoAsaTemplates().AddCiscoNxosTemplates().AddCiscoXrTemplates().AddCiscoIosTemplates();
				}
			});

		// Assert
		AssertServedPlatforms(provider, true, true, true, true);
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
		Assert.Empty(EngineFindingsOf(provider));
	}

	/// <summary>
	/// Verifies that removing the packs from a host that does not hold them is information of the feature log and not an exception: one finding for each of the four packs, in the order IOS, IOS XR, NX-OS and ASA, with fixed text, with the id of the pack as the key, and nothing
	/// is served.
	/// </summary>
	[Fact]
	public void RemoveCiscoTemplates_WithoutThePacks_IsInformationForEachPackInOrderAndNotAnException()
	{
		// Arrange
		using ServiceProvider provider = Host(static drivers => drivers.AddCiscoDrivers(), static templates => templates.RemoveCiscoTemplates());

		// Act
		FeatureFinding[] findings = EngineFindingsOf(provider);

		// Assert
		Assert.Equal(
			[
				new FeatureFinding(SEAM, "cisco-ios-templates", null, FeatureSeverity.Information, NOTHING_TO_REMOVE_TEXT, ENGINE_OWNER),
				new FeatureFinding(SEAM, "cisco-xr-templates", null, FeatureSeverity.Information, NOTHING_TO_REMOVE_TEXT, ENGINE_OWNER),
				new FeatureFinding(SEAM, "cisco-nxos-templates", null, FeatureSeverity.Information, NOTHING_TO_REMOVE_TEXT, ENGINE_OWNER),
				new FeatureFinding(SEAM, "cisco-asa-templates", null, FeatureSeverity.Information, NOTHING_TO_REMOVE_TEXT, ENGINE_OWNER),
			],
			findings);
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
		AssertServedPlatforms(provider, false, false, false, false);
	}

	/// <summary>
	/// Verifies that the remove verb of one platform, called on a host that does not hold the pack, is information about the pack of that platform only, with its id as the key.
	/// </summary>
	/// <param name="key">The short name of the platform.</param>
	/// <param name="packId">The id of the pack that the verb names.</param>
	[Theory]
	[InlineData(IOS, "cisco-ios-templates")]
	[InlineData(XR, "cisco-xr-templates")]
	[InlineData(NXOS, "cisco-nxos-templates")]
	[InlineData(ASA, "cisco-asa-templates")]
	public void RemoveTheVerbOfOnePlatform_WithoutThePack_IsInformationAboutThatPackOnly(string key, string packId)
	{
		// Arrange
		using ServiceProvider provider = Host(static drivers => drivers.AddCiscoDrivers(), templates => RemovePacksOf(templates, key));

		// Act
		FeatureFinding finding = Assert.Single(EngineFindingsOf(provider));

		// Assert
		Assert.Equal(new FeatureFinding(SEAM, packId, null, FeatureSeverity.Information, NOTHING_TO_REMOVE_TEXT, ENGINE_OWNER), finding);
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
	}
}
