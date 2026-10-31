// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests, through a real container that uses the TextExtract template engine, of what the packs of the Cisco package serve and when: a real output of each platform is parsed by the pack of its platform, a pack is served only while a driver that lists its platform is
/// registered (the aliases <c>cisco_xe</c> and <c>cisco_ioswlc</c> reach the IOS templates through the fallback of the IOS driver), and the verbs that replace and remove one template change what is parsed and report what they could not apply.
/// </summary>
/// <remarks>
/// <para>
/// The hosts are built with <c>AddNetTiller</c>, the driver verbs of this package (and no others) and <c>UseTextExtractTemplates</c> with the verbs of this package, with the options of the engine as they are by default. The outputs are four real device outputs written out in
/// <see cref="CiscoTemplateSamples"/>, with the records the packs parse them to; a platform that is not served answers <see cref="ParseStatus.TemplateNotFound"/> and no record. Every expected record, count, finding and text is a literal written out here or there, so a change
/// of what a pack serves is a deliberate change of a test. The calls that the verbs make on a templates scope are in <see cref="CiscoTemplateVerbTests"/>, and what the packs hold is in <see cref="CiscoTemplateDataTests"/>.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoTemplateReadTimeTests
{
	private const string IOS = "ios";

	private const string XR = "xr";

	private const string NXOS = "nxos";

	private const string ASA = "asa";

	private const string ALL = "all";

	private const string NONE = "none";

	// The fixed texts of the findings that the engine writes about the calls of the verbs, written out here so that a change of the wording is a deliberate change of this test.
	private const string NOTHING_TO_REMOVE_TEXT = "There was no pack with this id to remove, so this call changed nothing.";

	private const string UPDATE_OF_ABSENT_TEXT = "There was no template of this name for this platform in a template pack, so this call changed nothing.";

	private const string REMOVE_OF_ABSENT_TEXT = "No pack holds this template, so nothing changed; templates of a directory or a provider are not removed by this call.";

	private const string ENGINE_OWNER = "GoldBull.NetTiller.Templates.TextExtract";

	private const string SEAM = "template-engine";

	private static ServiceProvider Host(Action<IDriversBuilder> drivers, Action<ITemplatesBuilder> templates)
	{
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTiller();
		_ = builder.ConfigureDrivers(drivers);
		_ = builder.UseTextExtractTemplates(templates);
		return services.BuildServiceProvider();
	}

	private static IDriversBuilder AddDriversOf(IDriversBuilder drivers, string key) => key switch
	{
		IOS => drivers.AddCiscoIosDriver(),
		XR => drivers.AddCiscoXrDriver(),
		NXOS => drivers.AddCiscoNxosDriver(),
		ASA => drivers.AddCiscoAsaDriver(),
		ALL => drivers.AddCiscoDrivers(),
		NONE => drivers,
		_ => throw new ArgumentOutOfRangeException(nameof(key), key, "Unknown key."),
	};

	private static ITemplatesBuilder AddPacksOf(ITemplatesBuilder templates, string key) => key switch
	{
		IOS => templates.AddCiscoIosTemplates(),
		XR => templates.AddCiscoXrTemplates(),
		NXOS => templates.AddCiscoNxosTemplates(),
		ASA => templates.AddCiscoAsaTemplates(),
		ALL => templates.AddCiscoTemplates(),
		NONE => templates,
		_ => throw new ArgumentOutOfRangeException(nameof(key), key, "Unknown key."),
	};

	private static ITemplatesBuilder RemovePacksOf(ITemplatesBuilder templates, string key) => key switch
	{
		IOS => templates.RemoveCiscoIosTemplates(),
		XR => templates.RemoveCiscoXrTemplates(),
		NXOS => templates.RemoveCiscoNxosTemplates(),
		ASA => templates.RemoveCiscoAsaTemplates(),
		ALL => templates.RemoveCiscoTemplates(),
		NONE => templates,
		_ => throw new ArgumentOutOfRangeException(nameof(key), key, "Unknown key."),
	};

	private static ITemplatesBuilder UpdateOne(ITemplatesBuilder templates, string key, string name, string content) => key switch
	{
		IOS => templates.UpdateCiscoIosTemplate(name, content),
		XR => templates.UpdateCiscoXrTemplate(name, content),
		NXOS => templates.UpdateCiscoNxosTemplate(name, content),
		ASA => templates.UpdateCiscoAsaTemplate(name, content),
		_ => throw new ArgumentOutOfRangeException(nameof(key), key, "Unknown key."),
	};

	private static ITemplatesBuilder RemoveTemplateOne(ITemplatesBuilder templates, string key, string name) => key switch
	{
		IOS => templates.RemoveCiscoIosTemplate(name),
		XR => templates.RemoveCiscoXrTemplate(name),
		NXOS => templates.RemoveCiscoNxosTemplate(name),
		ASA => templates.RemoveCiscoAsaTemplate(name),
		_ => throw new ArgumentOutOfRangeException(nameof(key), key, "Unknown key."),
	};

	private static ParseOutcome ParseOf(ServiceProvider provider, CiscoTemplateSample sample) => provider.GetRequiredService<ICliOutputParser>().TryParse(sample.Platform, sample.Command, sample.Output);

	private static string[] Flat(IEnumerable<IEnumerable<string>> records) => [.. records.Select(static lines => string.Join('\n', lines))];

	private static IReadOnlyList<IReadOnlyList<string>>? RecordsIf(bool served, CiscoTemplateSample sample) => served ? sample.Records : null;

	// A null expectation is a platform that is not served: no template is found and no record comes back.
	private static void AssertPlatform(ServiceProvider provider, CiscoTemplateSample sample, IReadOnlyList<IReadOnlyList<string>>? expected)
	{
		ParseOutcome outcome = ParseOf(provider, sample);
		if (expected is null)
		{
			Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
			Assert.Empty(outcome.Records);
		}
		else
		{
			Assert.Equal(ParseStatus.Parsed, outcome.Status);
			Assert.Equal(Flat(expected), Flat(CiscoTemplateSamples.LinesOf(outcome)));
		}
	}

	private static void AssertServedPlatforms(ServiceProvider provider, bool ios, bool xr, bool nxos, bool asa)
	{
		AssertPlatform(provider, CiscoTemplateSamples.Ios, RecordsIf(ios, CiscoTemplateSamples.Ios));
		AssertPlatform(provider, CiscoTemplateSamples.Xr, RecordsIf(xr, CiscoTemplateSamples.Xr));
		AssertPlatform(provider, CiscoTemplateSamples.Nxos, RecordsIf(nxos, CiscoTemplateSamples.Nxos));
		AssertPlatform(provider, CiscoTemplateSamples.Asa, RecordsIf(asa, CiscoTemplateSamples.Asa));
	}

	private static FeatureFinding[] EngineFindingsOf(ServiceProvider provider) => [.. provider.GetRequiredService<FeatureCatalog>().Findings.Where(static finding => finding.Seam == SEAM)];

	// What a session gets from the structured chain for a device type: the platform name first, then the fallbacks of the driver that the name resolves to, as the records written in the form of CiscoTemplateSamples.LinesOf.
	private static string[] ChainRecordsOf(ServiceProvider provider, string deviceType, CiscoTemplateSample sample)
	{
		StructuredParseOutcome outcome = provider.GetRequiredService<StructuredOutputParserChain>().TryParse(deviceType, sample.Command, sample.Output, cancellationToken: TestContext.Current.CancellationToken);
		Assert.Equal(StructuredParseStatus.Parsed, outcome.Status);
		JsonArray rows = Assert.IsType<JsonArray>(outcome.Node);
		return
		[
			.. rows.Select(static row =>
			{
				JsonObject properties = Assert.IsType<JsonObject>(row);
				string[] scalars = [.. properties.Where(static property => property.Value is JsonValue).OrderBy(static property => property.Key, StringComparer.Ordinal).Select(static property => property.Key + "=" + property.Value!.GetValue<string>())];
				string[] lists = [.. properties.Where(static property => property.Value is JsonArray).OrderBy(static property => property.Key, StringComparer.Ordinal).Select(static property => property.Key + "[]=" + string.Join('|', ((JsonArray)property.Value!).Select(static item => item!.GetValue<string>())))];
				return string.Join('\n', [.. scalars, .. lists]);
			}),
		];
	}

	/// <summary>
	/// Verifies the example of the owner: a container that uses the template engine with the one call <c>AddCiscoTemplates</c> and holds the drivers of this package parses a real output of the ASA with the pack of the ASA, to the record that the fixture of the output
	/// holds, with no problem in the feature log.
	/// </summary>
	[Fact]
	public void UseTextExtractTemplates_WithTheOwnerExample_ParsesARealAsaOutputByThePackOfTheAsa()
	{
		// Arrange
		using ServiceProvider provider = Host(static drivers => drivers.AddCiscoDrivers(), static templates => templates.AddCiscoTemplates());

		// Act
		ParseOutcome outcome = ParseOf(provider, CiscoTemplateSamples.Asa);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		ParsedRecord parsed = Assert.Single(outcome.Records);
		Assert.Equal("Primary", parsed.Values["role"]);
		Assert.Equal("98.1(1)86", parsed.Values["sw_version"]);
		Assert.Equal(["inside", "outside", "dmz"], parsed.ListValues["interfaces"]);
		Assert.Equal(Flat(CiscoTemplateSamples.Asa.Records), Flat(CiscoTemplateSamples.LinesOf(outcome)));
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
		Assert.Empty(EngineFindingsOf(provider));
	}

	/// <summary>
	/// Verifies that replacing a template of the ASA pack makes the parse follow the new content: the output that parsed to 29 columns now parses to the two columns that the new template captures, and a pack of another platform is not touched.
	/// </summary>
	[Fact]
	public void UpdateCiscoAsaTemplate_AfterThePackOfTheAsa_MakesTheParseFollowTheNewContent()
	{
		// Arrange
		string content = """
			textextract 1

			field STATE `\S+`
			field LAN_INTF `\S+`

			at-end discard

			state Start
				match `Failover\s+{{STATE}}\s*$`
				match `Failover\s+LAN\s+Interface:\s+\S+\s+{{LAN_INTF}}\s+\(.*$` then emit
			""";
		using ServiceProvider provider = Host(static drivers => drivers.AddCiscoDrivers(), templates => templates.AddCiscoTemplates().UpdateCiscoAsaTemplate("cisco_asa_show_failover", content));

		// Act
		ParseOutcome outcome = ParseOf(provider, CiscoTemplateSamples.Asa);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(["lan_intf=GigabitEthernet0/4\nstate=On"], Flat(CiscoTemplateSamples.LinesOf(outcome)));
		AssertPlatform(provider, CiscoTemplateSamples.Ios, CiscoTemplateSamples.Ios.Records);
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
		Assert.Empty(EngineFindingsOf(provider));
	}

	/// <summary>
	/// Verifies that an update before the pack is added changes nothing and is a problem of the feature log with fixed text that names the platform and the template: the pack that is added afterwards serves its own content.
	/// </summary>
	[Fact]
	public void UpdateCiscoAsaTemplate_BeforeThePackOfTheAsa_IsAProblemAndThePackServesItsOwnContent()
	{
		// Arrange
		using ServiceProvider provider = Host(
			static drivers => drivers.AddCiscoDrivers(),
			static templates => templates.UpdateCiscoAsaTemplate("cisco_asa_show_failover", CiscoTemplateSamples.Asa.UpdatedContent).AddCiscoAsaTemplates());

		// Act
		FeatureFinding finding = Assert.Single(provider.GetRequiredService<FeatureCatalog>().OpenProblems);

		// Assert
		Assert.Equal(new FeatureFinding(SEAM, "cisco_asa.cisco_asa_show_failover", null, FeatureSeverity.Problem, UPDATE_OF_ABSENT_TEXT, ENGINE_OWNER), finding);
		AssertPlatform(provider, CiscoTemplateSamples.Asa, CiscoTemplateSamples.Asa.Records);
	}

	/// <summary>
	/// Verifies that removing a template of the ASA pack makes the command that the template parses no longer parse through the pack: the engine finds no template for it and no record comes back, while the other platforms are served as before.
	/// </summary>
	[Fact]
	public void RemoveCiscoAsaTemplate_AfterThePackOfTheAsa_StopsTheCommandFromParsing()
	{
		// Arrange
		using ServiceProvider provider = Host(static drivers => drivers.AddCiscoDrivers(), static templates => templates.AddCiscoTemplates().RemoveCiscoAsaTemplate("cisco_asa_show_failover"));

		// Act
		ParseOutcome outcome = ParseOf(provider, CiscoTemplateSamples.Asa);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Empty(outcome.Records);
		AssertServedPlatforms(provider, true, true, true, false);
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
		Assert.Empty(EngineFindingsOf(provider));
	}

	/// <summary>
	/// Verifies that removing a template that the pack does not hold, and removing a template before the pack is added, change nothing and are information of the feature log with fixed text, with no problem: the ASA output is still parsed by the pack.
	/// </summary>
	[Fact]
	public void RemoveCiscoAsaTemplate_OfATemplateThePackLacksOrBeforeThePack_IsInformationAndChangesNothing()
	{
		// Arrange
		using ServiceProvider provider = Host(
			static drivers => drivers.AddCiscoDrivers(),
			static templates => templates.RemoveCiscoAsaTemplate("cisco_asa_show_failover").AddCiscoAsaTemplates().RemoveCiscoAsaTemplate("cisco_asa_show_nothing"));

		// Act
		FeatureFinding[] findings = EngineFindingsOf(provider);

		// Assert
		Assert.Equal(
			[
				new FeatureFinding(SEAM, "cisco_asa.cisco_asa_show_failover", null, FeatureSeverity.Information, REMOVE_OF_ABSENT_TEXT, ENGINE_OWNER),
				new FeatureFinding(SEAM, "cisco_asa.cisco_asa_show_nothing", null, FeatureSeverity.Information, REMOVE_OF_ABSENT_TEXT, ENGINE_OWNER),
			],
			findings);
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
		AssertPlatform(provider, CiscoTemplateSamples.Asa, CiscoTemplateSamples.Asa.Records);
	}

	/// <summary>
	/// Verifies, for each platform, that the verb that replaces a template of its pack changes what that platform parses to the records of the new content and leaves the other three platforms parsing as before.
	/// </summary>
	/// <param name="key">The short name of the platform whose template is replaced.</param>
	[Theory]
	[InlineData(IOS)]
	[InlineData(XR)]
	[InlineData(NXOS)]
	[InlineData(ASA)]
	public void UpdateTheTemplateVerbOfOnePlatform_AfterTheFourPacks_ChangesTheParseOfThatPlatformOnly(string key)
	{
		// Arrange
		CiscoTemplateSample changed = CiscoTemplateSamples.Of(key);
		using ServiceProvider provider = Host(static drivers => drivers.AddCiscoDrivers(), templates => UpdateOne(templates.AddCiscoTemplates(), key, changed.TemplateName, changed.UpdatedContent));

		// Assert
		AssertPlatform(provider, CiscoTemplateSamples.Ios, key == IOS ? CiscoTemplateSamples.Ios.UpdatedRecords : CiscoTemplateSamples.Ios.Records);
		AssertPlatform(provider, CiscoTemplateSamples.Xr, key == XR ? CiscoTemplateSamples.Xr.UpdatedRecords : CiscoTemplateSamples.Xr.Records);
		AssertPlatform(provider, CiscoTemplateSamples.Nxos, key == NXOS ? CiscoTemplateSamples.Nxos.UpdatedRecords : CiscoTemplateSamples.Nxos.Records);
		AssertPlatform(provider, CiscoTemplateSamples.Asa, key == ASA ? CiscoTemplateSamples.Asa.UpdatedRecords : CiscoTemplateSamples.Asa.Records);
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
		Assert.Empty(EngineFindingsOf(provider));
	}

	/// <summary>
	/// Verifies, for each platform, that the verb that removes a template of its pack stops the command of that template from parsing and leaves the other three platforms parsing as before.
	/// </summary>
	/// <param name="key">The short name of the platform whose template is removed.</param>
	[Theory]
	[InlineData(IOS)]
	[InlineData(XR)]
	[InlineData(NXOS)]
	[InlineData(ASA)]
	public void RemoveTheTemplateVerbOfOnePlatform_AfterTheFourPacks_StopsTheCommandOfThatPlatformOnly(string key)
	{
		// Arrange
		CiscoTemplateSample removed = CiscoTemplateSamples.Of(key);
		using ServiceProvider provider = Host(static drivers => drivers.AddCiscoDrivers(), templates => RemoveTemplateOne(templates.AddCiscoTemplates(), key, removed.TemplateName));

		// Assert
		AssertServedPlatforms(provider, key != IOS, key != XR, key != NXOS, key != ASA);
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
		Assert.Empty(EngineFindingsOf(provider));
	}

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
