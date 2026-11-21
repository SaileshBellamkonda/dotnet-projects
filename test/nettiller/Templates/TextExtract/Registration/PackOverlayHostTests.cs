// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Parsing;
using GoldBull.NetTiller.Templates.TextExtract.Providers;
using static GoldBull.NetTiller.Templates.TextExtract.Providers.PackSamples;
using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;
using static GoldBull.NetTiller.Templates.TextExtract.Registration.TemplateProviderHosts;

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

/// <summary>
/// Tests, through a real host, of the single-template overlay of the template packs: an update replaces the content of a template that a pack holds, a removal hides it so that the next source or the fallback platform answers, the
/// problems of a call that cannot apply are start-up problems that name the template and never repeat its content, and the overlay stops at the packs of the engine.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PackOverlayHostTests : IDisposable
{
	private const string OWNER = "Contoso.Templates";
	private const string ASA = "cisco_asa";
	private const string PACK_COMMAND = "show pack";
	private const string PROVIDER_COMMAND = "show prov";
	private const string PACK_TEMPLATE = "pack_t";
	private const string NXOS = "cisco_nxos";
	private const string SHARED_TEMPLATE = "shared_t";
	private const string SENTINEL = "SENTINELWORD";

	private readonly TemporaryTemplateDirectory _directory = new();

	/// <summary>Deletes the temporary directory.</summary>
	public void Dispose() => _directory.Dispose();

	private static CountingTemplateSource LabelledSource(string label, string platform, string command) =>
		Source(Catalog((platform, command, label + "_t")), new Dictionary<string, string> { [label + "_t"] = Identified(label) });

	private static ServiceProvider Host(Action<ITemplatesBuilder> templates, string? directory = null, ITextExtractTemplateProvider? provider = null)
	{
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(templates, options =>
		{
			options.TemplateDirectory = directory;
			if (provider is not null)
			{
				options.Providers.Add(provider);
			}
		});
		return services.BuildServiceProvider();
	}

	private static ParseOutcome ParseOn(ServiceProvider provider, string platform, string command) => provider.GetRequiredService<ICliOutputParser>().TryParse(platform, command, "x\n");

	private static ParseOutcome ParseByName(ServiceProvider provider, string platform, string name) =>
		provider.GetRequiredService<ICliOutputParser>().TryParse(platform, PACK_COMMAND, "x\n", hostname: null, templateName: name);

	private static FeatureFinding[] FindingsAbout(ServiceProvider provider, string key) => [.. provider.GetRequiredService<FeatureCatalog>().Findings.Where(finding => finding.Key == key)];

	private static StructuredParseOutcome ThroughTheChain(ServiceProvider provider, string platform, string command, string output) =>
		provider.GetRequiredService<StructuredOutputParserChain>().TryParse(platform, command, output, cancellationToken: TestContext.Current.CancellationToken);

	/// <summary>An update replaces the content of a template that a pack holds, for the lookup by platform and command; without an update the pack answers with its own content.</summary>
	/// <param name="update">Whether the template is updated.</param>
	/// <param name="expectedLabel">The label that the record carries.</param>
	[Theory]
	[InlineData(false, "pack")]
	[InlineData(true, "updated")]
	public void Parse_AfterUpdatingATemplate_TheUpdatedContentIsServed(bool update, string expectedLabel)
	{
		// Arrange
		using ServiceProvider provider = Host(templates =>
		{
			_ = templates.AddPack(OWNER, Pack("asa-pack", LabelledSource("pack", ASA, PACK_COMMAND), ASA));
			if (update)
			{
				_ = templates.UpdateTemplate(OWNER, ASA, PACK_TEMPLATE, Identified("updated"));
			}
		});

		// Act
		ParseOutcome outcome = ParseOn(provider, ASA, PACK_COMMAND);

		// Assert
		Assert.Equal(expectedLabel, LabelOf(outcome));
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
	}

	/// <summary>An update replaces the content for a template that a caller names too: the name has no platform, and the pack answers with the updated content.</summary>
	[Fact]
	public void Parse_NamedTemplate_AfterAnUpdate_IsAnsweredWithTheUpdatedContent()
	{
		// Arrange
		using ServiceProvider provider = Host(templates => templates
			.AddPack(OWNER, Pack("asa-pack", LabelledSource("pack", ASA, PACK_COMMAND), ASA))
			.UpdateTemplate(OWNER, ASA, PACK_TEMPLATE, Identified("updated")));

		// Act
		ParseOutcome outcome = ParseByName(provider, ASA, PACK_TEMPLATE);

		// Assert
		Assert.Equal("updated", LabelOf(outcome));
	}

	/// <summary>Two updates of one template leave the content of the last one, whichever way the first one read.</summary>
	[Fact]
	public void Parse_AfterTwoUpdatesOfOneTemplate_TheLastOneWins()
	{
		// Arrange
		using ServiceProvider provider = Host(templates => templates
			.AddPack(OWNER, Pack("asa-pack", LabelledSource("pack", ASA, PACK_COMMAND), ASA))
			.UpdateTemplate(OWNER, ASA, PACK_TEMPLATE, Identified("first"))
			.UpdateTemplate(OWNER, ASA, PACK_TEMPLATE, Identified("second")));

		// Act
		ParseOutcome outcome = ParseOn(provider, ASA, PACK_COMMAND);

		// Assert
		Assert.Equal("second", LabelOf(outcome));
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
	}

	/// <summary>
	/// A removed template falls through to the next source: the pack of the Arista package, asked after the pack, answers the command for the platform of the pack. Without the removal the pack answers.
	/// </summary>
	/// <param name="remove">Whether the template is removed.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Parse_AfterRemovingATemplate_TheNextSourceAnswers(bool remove)
	{
		// Arrange
		using ServiceProvider provider = Host(
			templates =>
			{
				_ = templates.AddPack(OWNER, Pack("eos-pack", LabelledSource("pack", ARISTA_PLATFORM, ARISTA_HOSTNAME_COMMAND), ARISTA_PLATFORM)).AddAristaTemplates();
				if (remove)
				{
					_ = templates.RemoveTemplate(OWNER, ARISTA_PLATFORM, PACK_TEMPLATE);
				}
			});

		// Act
		ParseOutcome outcome = ParseOn(provider, ARISTA_PLATFORM, ARISTA_HOSTNAME_COMMAND);
		ParseOutcome parsed = provider.GetRequiredService<ICliOutputParser>().TryParse(ARISTA_PLATFORM, ARISTA_HOSTNAME_COMMAND, ARISTA_HOSTNAME_OUTPUT, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, parsed.Status);
		Assert.Equal(remove, !parsed.Records[0].Values.ContainsKey("pack"));
		Assert.Equal(!remove, outcome.Status == ParseStatus.Parsed && outcome.Records[0].Values.ContainsKey("pack"));
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
	}

	/// <summary>
	/// A removed template of a platform makes the lookup of that platform report that there is no template, not a failure, so that the adapter asks the fallback platform of the device type: the pack of <c>cisco_ioswlc</c> answers
	/// first, and once its template is removed the pack of the Cisco package answers for the fallback platform <c>cisco_ios</c>.
	/// </summary>
	/// <param name="remove">Whether the template of the pack is removed.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void TheChain_AfterRemovingATemplate_TheFallbackPlatformAnswers(bool remove)
	{
		// Arrange
		using ServiceProvider provider = Host(
			templates =>
			{
				_ = templates.AddPack(OWNER, Pack("wlc-pack", LabelledSource("wlc", "cisco_ioswlc", BundleSamples.VERSION_COMMAND), "cisco_ioswlc"));
				_ = templates.AddCiscoIosTemplates();
				if (remove)
				{
					_ = templates.RemoveTemplate(OWNER, "cisco_ioswlc", "wlc_t");
				}
			});

		// Act
		StructuredParseOutcome outcome = ThroughTheChain(provider, "cisco_ioswlc", BundleSamples.VERSION_COMMAND, BundleSamples.SHOW_VERSION);

		// Assert
		Assert.Equal(StructuredParseStatus.Parsed, outcome.Status);
		Assert.Equal(!remove, outcome.Node!.ToJsonString().Contains("\"wlc\"", StringComparison.Ordinal));
	}

	/// <summary>A removed template is not known by name either: the pack does not answer it, so the next source does, and without a next source the answer is that the template is not known.</summary>
	[Fact]
	public void Parse_NamedTemplate_AfterRemovingIt_IsNotKnown()
	{
		// Arrange
		using ServiceProvider provider = Host(templates => templates
			.AddPack(OWNER, Pack("asa-pack", LabelledSource("pack", ASA, PACK_COMMAND), ASA))
			.RemoveTemplate(OWNER, ASA, PACK_TEMPLATE));

		// Act
		ParseOutcome outcome = ParseByName(provider, ASA, PACK_TEMPLATE);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
	}

	/// <summary>
	/// An update of a template that no pack holds is a start-up problem that names the platform and the template, with fixed text; the content of the call is nowhere in the finding or in the failure of the start.
	/// </summary>
	[Fact]
	public void Update_OfATemplateNoPackHolds_IsAStartUpProblemThatNamesTheTemplateOnly()
	{
		// Arrange
		string content = Identified("SENTINELFIELD");
		using ServiceProvider provider = Host(templates => templates
			.AddPack(OWNER, Pack("asa-pack", LabelledSource("pack", ASA, PACK_COMMAND), ASA))
			.UpdateTemplate(OWNER, ASA, "no_such_t", content));

		// Act
		FeatureFinding finding = Assert.Single(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		// Assert
		Assert.Equal(new FeatureFinding("template-engine", "cisco_asa.no_such_t", null, FeatureSeverity.Problem, "There was no template of this name for this platform in a template pack, so this call changed nothing.", "GoldBull.NetTiller.Templates.TextExtract"), finding);
		Assert.Contains("(key 'cisco_asa.no_such_t')", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("SENTINELFIELD", finding.Text + finding.Key + failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// An update whose content has errors is a start-up problem that names the platform and the template with fixed text, and the content is not applied: the template keeps the content it had. No diagnostic code and no diagnostic
	/// message, which can echo the template, is in the finding, in the failure of the start, or in the outcome of a parse. The precondition shows that the diagnostics of the content do echo the sentinel.
	/// </summary>
	[Fact]
	public void Update_WithBrokenContent_IsAStartUpProblemThatNeverRepeatsTheContent()
	{
		// Arrange
		string content = $"textextract 1\n\nfield NAME `\\S+`\n\nstate Start\n\t{SENTINEL} `x`\n";
		TemplateParseResult parsed = TextExtractTemplate.Parse(content);
		Assert.False(parsed.Succeeded);
		Assert.Contains(parsed.Diagnostics, static diagnostic => diagnostic.Message.Contains(SENTINEL, StringComparison.Ordinal));
		using ServiceProvider provider = Host(templates => templates
			.AddPack(OWNER, Pack("asa-pack", LabelledSource("pack", ASA, PACK_COMMAND), ASA))
			.UpdateTemplate(OWNER, ASA, PACK_TEMPLATE, content));

		// Act
		FeatureFinding finding = Assert.Single(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
		ParseOutcome outcome = ParseOn(provider, ASA, PACK_COMMAND);

		// Assert
		Assert.Equal(new FeatureFinding("template-engine", "cisco_asa.pack_t", null, FeatureSeverity.Problem, "The new content of the template has errors, so this call changed nothing.", "GoldBull.NetTiller.Templates.TextExtract"), finding);
		Assert.Equal("pack", LabelOf(outcome));
		Assert.DoesNotContain(SENTINEL, finding.Text + finding.Key + failure.Message + outcome.Error, StringComparison.Ordinal);
	}

	/// <summary>A removal of a template that no pack holds is information, with fixed text, and the host starts.</summary>
	[Fact]
	public void Remove_OfATemplateNoPackHolds_IsInformationAndTheHostStarts()
	{
		// Arrange
		using ServiceProvider provider = Host(templates => templates
			.AddPack(OWNER, Pack("asa-pack", LabelledSource("pack", ASA, PACK_COMMAND), ASA))
			.RemoveTemplate(OWNER, ASA, "no_such_t"));

		// Act
		FeatureFinding finding = Assert.Single(FindingsAbout(provider, "cisco_asa.no_such_t"));

		// Assert
		Assert.Equal(new FeatureFinding("template-engine", "cisco_asa.no_such_t", null, FeatureSeverity.Information, "No pack holds this template, so nothing changed; templates of a directory or a provider are not removed by this call.", "GoldBull.NetTiller.Templates.TextExtract"), finding);
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
		Assert.Equal("pack", LabelOf(ParseOn(provider, ASA, PACK_COMMAND)));
	}

	/// <summary>
	/// The overlay stops at the packs of the engine: a template that only the template directory or only a provider of the options holds is not held by a pack, so an update of it is a start-up problem that names it, and the template is served
	/// as it was.
	/// </summary>
	/// <param name="inTheDirectory">Whether the template is the one of the directory; otherwise it is the template of a provider of the options.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Update_OfATemplateOfTheDirectoryOrAProvider_IsAStartUpProblem_AndTheTemplateIsServedAsItWas(bool inTheDirectory)
	{
		// Arrange
		string directory = _directory.WriteCollection(Catalog((ASA, "show dir", "dir_t")), new Dictionary<string, string> { ["dir_t"] = Identified("dir") });
		string template = inTheDirectory ? "dir_t" : IdentifyingName("prov", PROVIDER_COMMAND);
		string command = inTheDirectory ? "show dir" : PROVIDER_COMMAND;
		using ServiceProvider provider = Host(templates => templates.UpdateTemplate(OWNER, ASA, template, Identified("updated")), directory: inTheDirectory ? directory : null, provider: inTheDirectory ? null : Identifying("prov", ASA, PROVIDER_COMMAND));

		// Act
		FeatureFinding finding = Assert.Single(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
		ParseOutcome outcome = provider.GetRequiredService<ICliOutputParser>().TryParse(ASA, command, "x\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ASA + "." + template, finding.Key);
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.False(outcome.Records[0].Values.ContainsKey("updated"));
	}

	/// <summary>A template of a platform that no registered device type lists is not served after an update either: the changes stand behind the reachability of the platform, and the update is accepted because the pack holds the template.</summary>
	[Fact]
	public void Parse_AfterUpdatingATemplateOfAPlatformNoDriverLists_ItIsStillNotServed()
	{
		// Arrange
		using ServiceProvider provider = Host(templates => templates
			.AddPack(OWNER, Pack("nobody-pack", LabelledSource("pack", "nobody_os", PACK_COMMAND), "nobody_os"))
			.UpdateTemplate(OWNER, "nobody_os", PACK_TEMPLATE, Identified("updated")));
		Assert.DoesNotContain("nobody_os", provider.GetRequiredService<DeviceDriverRegistry>().DeviceTypes);

		// Act
		ParseOutcome outcome = ParseOn(provider, "nobody_os", PACK_COMMAND);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
	}

	/// <summary>
	/// A pack that is added again under the same id keeps the updates of the host, and a pack that was removed and added again starts with its own content: the updates went with the pack. The second pack has the same template under
	/// the same name, with content of its own.
	/// </summary>
	/// <param name="removeBetween">Whether the pack is removed before it is added again.</param>
	/// <param name="expectedLabel">The label that the record carries.</param>
	[Theory]
	[InlineData(false, "updated")]
	[InlineData(true, "second")]
	public void Parse_AfterAddingThePackAgain_TheUpdateStaysUnlessThePackWasRemoved(bool removeBetween, string expectedLabel)
	{
		// Arrange
		using ServiceProvider provider = Host(templates =>
		{
			_ = templates
				.AddPack(OWNER, Pack("asa-pack", LabelledSource("pack", ASA, PACK_COMMAND), ASA))
				.UpdateTemplate(OWNER, ASA, PACK_TEMPLATE, Identified("updated"));
			if (removeBetween)
			{
				_ = templates.RemovePack(OWNER, "asa-pack");
			}

			_ = templates.AddPack(OWNER, Pack("asa-pack", Source(Catalog((ASA, PACK_COMMAND, PACK_TEMPLATE)), new Dictionary<string, string> { [PACK_TEMPLATE] = Identified("second") }), ASA));
		});

		// Act
		ParseOutcome outcome = ParseOn(provider, ASA, PACK_COMMAND);

		// Assert
		Assert.Equal(expectedLabel, LabelOf(outcome));
	}

	/// <summary>An update of a template that two packs hold reaches both: the first pack in the order of the packs answers with the new content, and so does the second once the first is not asked.</summary>
	[Fact]
	public void Parse_AfterUpdatingATemplateTwoPacksHold_BothPacksServeTheNewContent()
	{
		// Arrange
		CountingTemplateSource first = LabelledSource("pack", ASA, PACK_COMMAND);
		CountingTemplateSource second = LabelledSource("pack", ASA, "show other");
		using ServiceProvider provider = Host(templates => templates
			.AddPack(OWNER, Pack("first-pack", first, ASA))
			.AddPack(OWNER, Pack("second-pack", second, ASA))
			.UpdateTemplate(OWNER, ASA, PACK_TEMPLATE, Identified("updated")));

		// Act
		ParseOutcome byFirst = ParseOn(provider, ASA, PACK_COMMAND);
		ParseOutcome bySecond = ParseOn(provider, ASA, "show other");

		// Assert
		Assert.Equal("updated", LabelOf(byFirst));
		Assert.Equal("updated", LabelOf(bySecond));
	}

	/// <summary>A removal of a template that two packs hold hides it in both: neither pack answers the command of its row that lists the template, and no problem is written.</summary>
	[Fact]
	public void Parse_AfterRemovingATemplateTwoPacksHold_NeitherPackServesIt()
	{
		// Arrange
		using ServiceProvider provider = Host(templates => templates
			.AddPack(OWNER, Pack("first-pack", LabelledSource("pack", ASA, PACK_COMMAND), ASA))
			.AddPack(OWNER, Pack("second-pack", LabelledSource("pack", ASA, "show other"), ASA))
			.RemoveTemplate(OWNER, ASA, PACK_TEMPLATE));

		// Act
		ParseOutcome byFirst = ParseOn(provider, ASA, PACK_COMMAND);
		ParseOutcome bySecond = ParseOn(provider, ASA, "show other");

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, byFirst.Status);
		Assert.Equal(ParseStatus.TemplateNotFound, bySecond.Status);
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
	}

	// The pack of the Arista package answers the command for the platform of these rows: a record of its own template, with none of the labels of the synthetic packs of these tests.
	private static void AssertFromTheAristaPack(ParseOutcome outcome)
	{
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.DoesNotContain("pack", outcome.Records[0].Values.Keys);
		Assert.DoesNotContain("updated", outcome.Records[0].Values.Keys);
	}

	private static ParseOutcome ParseHostname(ServiceProvider provider) => provider.GetRequiredService<ICliOutputParser>().TryParse(ARISTA_PLATFORM, ARISTA_HOSTNAME_COMMAND, ARISTA_HOSTNAME_OUTPUT);

	private static TemplatePack HostnamePack() => Pack("eos-pack", LabelledSource("pack", ARISTA_PLATFORM, ARISTA_HOSTNAME_COMMAND), ARISTA_PLATFORM);

	/// <summary>
	/// A removal of a template that only the directory or only a provider of the options holds is information that says that nothing was removed, with fixed text, and the template is still served: the overlay stops at the packs of the engine, so this
	/// pins the default and not a removal.
	/// </summary>
	/// <param name="inTheDirectory">Whether the template is the one of the directory; otherwise it is the template of a provider of the options.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Remove_OfATemplateOfTheDirectoryOrAProvider_IsInformationThatSaysSo_AndTheTemplateIsStillServed(bool inTheDirectory)
	{
		// Arrange
		string directory = _directory.WriteCollection(Catalog((ASA, "show dir", "dir_t")), new Dictionary<string, string> { ["dir_t"] = Identified("dir") });
		string template = inTheDirectory ? "dir_t" : IdentifyingName("prov", PROVIDER_COMMAND);
		string command = inTheDirectory ? "show dir" : PROVIDER_COMMAND;
		using ServiceProvider provider = Host(templates => templates.RemoveTemplate(OWNER, ASA, template), directory: inTheDirectory ? directory : null, provider: inTheDirectory ? null : Identifying("prov", ASA, PROVIDER_COMMAND));

		// Act
		FeatureFinding finding = Assert.Single(FindingsAbout(provider, ASA + "." + template));
		ParseOutcome outcome = provider.GetRequiredService<ICliOutputParser>().TryParse(ASA, command, "x\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(new FeatureFinding("template-engine", ASA + "." + template, null, FeatureSeverity.Information, "No pack holds this template, so nothing changed; templates of a directory or a provider are not removed by this call.", "GoldBull.NetTiller.Templates.TextExtract"), finding);
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(inTheDirectory, outcome.Records[0].Values.ContainsKey("dir"));
	}

	/// <summary>An update and then a removal of one template leave it removed: the lookup misses in the pack and the pack of the Arista package, asked after it, answers, and no problem is written.</summary>
	[Fact]
	public void Parse_AfterUpdatingAndThenRemovingATemplate_ItIsGoneAndTheNextSourceAnswers()
	{
		// Arrange
		using ServiceProvider provider = Host(
			templates => templates.AddPack(OWNER, HostnamePack()).AddAristaTemplates().UpdateTemplate(OWNER, ARISTA_PLATFORM, PACK_TEMPLATE, Identified("updated")).RemoveTemplate(OWNER, ARISTA_PLATFORM, PACK_TEMPLATE));

		// Act
		ParseOutcome outcome = ParseHostname(provider);

		// Assert
		AssertFromTheAristaPack(outcome);
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().Findings);
	}

	/// <summary>An update after a removal is an update of a template that is not there: a start-up problem with the fixed text of the absent update, and the template stays removed, so the pack of the Arista package answers.</summary>
	[Fact]
	public void Parse_AfterRemovingAndThenUpdatingATemplate_TheUpdateIsAProblemAndItStaysRemoved()
	{
		// Arrange
		using ServiceProvider provider = Host(
			templates => templates.AddPack(OWNER, HostnamePack()).AddAristaTemplates().RemoveTemplate(OWNER, ARISTA_PLATFORM, PACK_TEMPLATE).UpdateTemplate(OWNER, ARISTA_PLATFORM, PACK_TEMPLATE, Identified("updated")));

		// Act
		FeatureFinding finding = Assert.Single(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
		ParseOutcome outcome = ParseHostname(provider);

		// Assert
		Assert.Equal(new FeatureFinding("template-engine", "arista_eos.pack_t", null, FeatureSeverity.Problem, "There was no template of this name for this platform in a template pack, so this call changed nothing.", "GoldBull.NetTiller.Templates.TextExtract"), finding);
		AssertFromTheAristaPack(outcome);
	}

	/// <summary>An update that is made before the pack is added is an update of an absent template: a start-up problem, and the pack that is added afterwards serves its own content.</summary>
	[Fact]
	public void Parse_AfterUpdatingBeforeAddingThePack_TheUpdateIsAProblemAndThePackKeepsItsContent()
	{
		// Arrange
		using ServiceProvider provider = Host(templates => templates
			.UpdateTemplate(OWNER, ASA, PACK_TEMPLATE, Identified("updated"))
			.AddPack(OWNER, Pack("asa-pack", LabelledSource("pack", ASA, PACK_COMMAND), ASA)));

		// Act
		FeatureFinding finding = Assert.Single(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
		ParseOutcome outcome = ParseOn(provider, ASA, PACK_COMMAND);

		// Assert
		Assert.Equal("cisco_asa.pack_t", finding.Key);
		Assert.Equal("pack", LabelOf(outcome));
	}

	/// <summary>
	/// The documented default of a removal: removing one template of a row that lists two hides the whole row, and the rows after it in the catalog are not tried for the same platform and command, so the lookup misses (a later row
	/// that lists a template of its own would answer if it were tried, and the row itself would be a failed lookup if it were served in part); a row that does not list the template is served as before.
	/// </summary>
	[Fact]
	public void Parse_AfterRemovingOneTemplateOfARowThatListsTwo_TheWholeRowIsHiddenAndLaterRowsAreNotTried()
	{
		// Arrange
		CountingTemplateSource source = Source(
			"catalog 1\nentry `cisco_asa` `show pack` uses pack_t, second_t\nentry `cisco_asa` `show pack` uses third_t\nentry `cisco_asa` `show other` uses other_t\n",
			new Dictionary<string, string> { ["pack_t"] = Identified("pack"), ["second_t"] = Identified("second"), ["third_t"] = Identified("third"), ["other_t"] = Identified("other") });
		using ServiceProvider provider = Host(templates => templates.AddPack(OWNER, Pack("asa-pack", source, ASA)).RemoveTemplate(OWNER, ASA, "second_t"));

		// Act
		ParseOutcome hidden = ParseOn(provider, ASA, PACK_COMMAND);
		ParseOutcome other = ParseOn(provider, ASA, "show other");

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, hidden.Status);
		Assert.Equal("other", LabelOf(other));
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
	}

	// One source that lists the template for two platforms, as the packs of a vendor that ships one folder do.
	private static CountingTemplateSource SharedSource() => Source(
		Catalog((ASA, PACK_COMMAND, SHARED_TEMPLATE), (NXOS, PACK_COMMAND, SHARED_TEMPLATE)),
		new Dictionary<string, string> { [SHARED_TEMPLATE] = Identified("base") });

	// The ASA pack first and the NX-OS pack after it, both over one source, then the calls of the row.
	private static ServiceProvider SharedHost(Func<ITemplatesBuilder, ITemplatesBuilder> calls)
	{
		CountingTemplateSource source = SharedSource();
		return Host(templates => _ = calls(templates.AddPack(OWNER, Pack("asa-pack", source, ASA)).AddPack(OWNER, Pack("nxos-pack", source, NXOS))));
	}

	/// <summary>
	/// A replacement made through a later pack over the same source is read when the template is asked for by name, which the first pack answers; the lookup by platform and command of the first pack, asked after the lookup by name, keeps the
	/// content of its source.
	/// </summary>
	[Fact]
	public void Parse_NamedTemplate_AfterAnUpdateThroughALaterPackOfTheSameSource_IsAnsweredWithTheNewContent()
	{
		// Arrange
		using ServiceProvider provider = SharedHost(static templates => templates.UpdateTemplate(OWNER, NXOS, SHARED_TEMPLATE, Identified("updated")));

		// Act
		ParseOutcome byName = ParseByName(provider, ASA, SHARED_TEMPLATE);
		ParseOutcome first = ParseOn(provider, ASA, PACK_COMMAND);
		ParseOutcome later = ParseOn(provider, NXOS, PACK_COMMAND);

		// Assert
		Assert.Equal("updated", LabelOf(byName));
		Assert.Equal("base", LabelOf(first));
		Assert.Equal("updated", LabelOf(later));
	}

	/// <summary>A removal made through a later pack over the same source hides the name; the lookup by platform and command of the first pack keeps serving the template.</summary>
	[Fact]
	public void Parse_NamedTemplate_AfterARemovalThroughALaterPackOfTheSameSource_FindsNoTemplate()
	{
		// Arrange
		using ServiceProvider provider = SharedHost(static templates => templates.RemoveTemplate(OWNER, NXOS, SHARED_TEMPLATE));

		// Act
		ParseOutcome byName = ParseByName(provider, ASA, SHARED_TEMPLATE);
		ParseOutcome first = ParseOn(provider, ASA, PACK_COMMAND);
		ParseOutcome later = ParseOn(provider, NXOS, PACK_COMMAND);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, byName.Status);
		Assert.Equal("base", LabelOf(first));
		Assert.Equal(ParseStatus.TemplateNotFound, later.Status);
	}

	/// <summary>By name the last call decides, whichever of the packs over one source it was made through.</summary>
	/// <param name="script">The calls, one word each: the platform whose template is updated, or removed with <c>-</c> before it.</param>
	/// <param name="expected">The label that the name answers with, or <c>none</c> when it finds no template.</param>
	[Theory]
	[InlineData("asa nxos", "nxos")]
	[InlineData("nxos asa", "asa")]
	[InlineData("asa nxos asa", "asa")]
	[InlineData("nxos -asa", "none")]
	[InlineData("-asa nxos", "nxos")]
	public void Parse_NamedTemplate_AfterChangesThroughBothPacks_TheLastCallDecides(string script, string expected)
	{
		// Arrange
		using ServiceProvider provider = SharedHost(templates =>
		{
			foreach (string word in script.Split(' '))
			{
				string label = word.TrimStart('-');
				string platform = label == "asa" ? ASA : NXOS;
				_ = word.StartsWith('-') ? templates.RemoveTemplate(OWNER, platform, SHARED_TEMPLATE) : templates.UpdateTemplate(OWNER, platform, SHARED_TEMPLATE, Identified(label));
			}

			return templates;
		});

		// Act
		ParseOutcome byName = ParseByName(provider, ASA, SHARED_TEMPLATE);

		// Assert
		Assert.Equal(expected, byName.Status == ParseStatus.TemplateNotFound ? "none" : LabelOf(byName));
	}

	/// <summary>Removing a pack takes its changes out of the answer by name, so the name falls back to the change that a pack which is still held has.</summary>
	[Fact]
	public void Parse_NamedTemplate_AfterThePackOfTheLastChangeWasRemoved_FallsBackToTheEarlierChange()
	{
		// Arrange
		using ServiceProvider provider = SharedHost(static templates => templates
			.UpdateTemplate(OWNER, ASA, SHARED_TEMPLATE, Identified("kept"))
			.UpdateTemplate(OWNER, NXOS, SHARED_TEMPLATE, Identified("dropped"))
			.RemovePack(OWNER, "nxos-pack"));

		// Act
		ParseOutcome byName = ParseByName(provider, ASA, SHARED_TEMPLATE);

		// Assert
		Assert.Equal("kept", LabelOf(byName));
	}

	/// <summary>Two packs that read sources of their own do not share a change: the first pack answers the name with its own content, although a later pack replaced its template of the same name.</summary>
	[Fact]
	public void Parse_NamedTemplate_OfPacksWithSourcesOfTheirOwn_DoesNotShareAChange()
	{
		// Arrange
		using ServiceProvider provider = Host(static templates => templates
			.AddPack(OWNER, Pack("asa-pack", SharedSource(), ASA))
			.AddPack(OWNER, Pack("nxos-pack", SharedSource(), NXOS))
			.UpdateTemplate(OWNER, NXOS, SHARED_TEMPLATE, Identified("updated")));

		// Act
		ParseOutcome byName = ParseByName(provider, ASA, SHARED_TEMPLATE);
		ParseOutcome later = ParseOn(provider, NXOS, PACK_COMMAND);

		// Assert
		Assert.Equal("base", LabelOf(byName));
		Assert.Equal("updated", LabelOf(later));
	}
}
