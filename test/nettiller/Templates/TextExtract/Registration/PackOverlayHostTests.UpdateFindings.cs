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

public sealed partial class PackOverlayHostTests
{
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
}
