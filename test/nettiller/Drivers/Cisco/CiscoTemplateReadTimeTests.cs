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
public sealed partial class CiscoTemplateReadTimeTests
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
}
