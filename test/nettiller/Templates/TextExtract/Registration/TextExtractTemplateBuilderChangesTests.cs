// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Providers;
using static GoldBull.NetTiller.Templates.TextExtract.Providers.PackSamples;
using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

/// <summary>
/// Tests of the single-template operations of the builder that TextExtract hands to the templates callback of its verb: which packs hold a template, what an update and a removal leave in the changes of a pack, the findings of a call that
/// finds nothing to change, the order of the calls, and what the builder reads of a pack and when.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TextExtractTemplateBuilderChangesTests
{
	private const string OWNER = "Contoso.Templates";
	private const string PACK_ID = "acme-pack";
	private const string PLATFORM = "acme_os";
	private const string TEMPLATE = "show_one";
	private const string SENTINEL = "SENTINELWORD";

	private static readonly string _contentOne = Identified("one");
	private static readonly string _contentTwo = Identified("two");

	private static TextExtractTemplateBuilder NewBuilder() => new(new ServiceCollection(), null);

	private static CountingTemplateSource SourceOf() => Source(Catalog((PLATFORM, "show one", TEMPLATE)), new Dictionary<string, string> { [TEMPLATE] = Identified("base") });

	private static TemplatePack PackOf(CountingTemplateSource? source = null, params IReadOnlyList<string> platforms) => Pack(PACK_ID, source ?? SourceOf(), platforms.Count == 0 ? [PLATFORM] : platforms);

	// The calls of a script, one word each, on a builder: add and again add a pack with the id of the pack of the tests (again is another instance of it), rmpack removes it, u1 and u2 update the template with two contents, bad updates it with
	// content that has errors, and r removes it.
	private static TextExtractTemplateBuilder Run(string script)
	{
		TextExtractTemplateBuilder builder = NewBuilder();
		foreach (string word in script.Split(' ', StringSplitOptions.RemoveEmptyEntries))
		{
			switch (word)
			{
				case "add" or "again":
					_ = builder.AddPack(OWNER, PackOf());
					break;
				case "rmpack":
					_ = builder.RemovePack(OWNER, PACK_ID);
					break;
				case "u1":
					_ = builder.UpdateTemplate(OWNER, PLATFORM, TEMPLATE, _contentOne);
					break;
				case "u2":
					_ = builder.UpdateTemplate(OWNER, PLATFORM, TEMPLATE, _contentTwo);
					break;
				case "bad":
					_ = builder.UpdateTemplate(OWNER, PLATFORM, TEMPLATE, $"textextract 1\n\n{SENTINEL}\n");
					break;
				case "r":
					_ = builder.RemoveTemplate(OWNER, PLATFORM, TEMPLATE);
					break;
				default:
					throw new InvalidOperationException($"The word '{word}' is not a call of the script.");
			}
		}

		return builder;
	}

	private static string ChangeOf(TextExtractTemplateBuilder builder)
	{
		if (!builder.Changes.TryGetValue(PACK_ID, out PackChanges? changes))
		{
			return "none";
		}

		if (changes.IsRemoved(TEMPLATE))
		{
			return "removed";
		}

		return changes.TryGetContent(TEMPLATE, out string? content) ? (content == _contentOne ? "one" : content == _contentTwo ? "two" : "other") : "none";
	}

	private static string FindingsOf(TextExtractTemplateBuilder builder)
	{
		builder.Flush();
		using ServiceProvider provider = ((ServiceCollection)builder.Services).BuildServiceProvider();
		return string.Join(',', (provider.GetService<FeatureCatalog>()?.Findings ?? []).Select(static finding => finding.Severity == FeatureSeverity.Problem ? "P" : "I"));
	}

	/// <summary>
	/// Verifies the order of the calls in one literal theory: the findings that each script writes, as I for information and P for a problem in call order, and what is left of the template of the pack (none, updated with the first or the
	/// second content, or removed). An update after a removal is an update of a template that is not there, a removal after an update removes it, the last valid update wins, an update before the pack is added is an update of an absent
	/// template, the same id added again keeps the changes of the earlier pack, and the removal of the pack takes them with it.
	/// </summary>
	/// <param name="script">The calls, one word each.</param>
	/// <param name="findings">The severities of the findings, in call order.</param>
	/// <param name="change">What is left of the template.</param>
	[Theory]
	[InlineData("add u1", "", "one")]
	[InlineData("add u1 u2", "", "two")]
	[InlineData("add u1 r", "", "removed")]
	[InlineData("add r u1", "P", "removed")]
	[InlineData("add r r", "I", "removed")]
	[InlineData("add r u1 u2", "P,P", "removed")]
	[InlineData("add u1 r u2", "P", "removed")]
	[InlineData("add bad", "P", "none")]
	[InlineData("add u1 bad", "P", "one")]
	[InlineData("u1 add", "P", "none")]
	[InlineData("r add", "I", "none")]
	[InlineData("add u1 again", "", "one")]
	[InlineData("add r again u1", "P", "removed")]
	[InlineData("add u1 rmpack", "", "none")]
	[InlineData("add u1 rmpack add", "", "none")]
	[InlineData("add u1 rmpack add u2", "", "two")]
	public void Calls_InAnOrder_LeaveTheChangesAndWriteTheFindingsOfThatOrder(string script, string findings, string change)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(script);
		TextExtractTemplateBuilder builder = Run(script);

		// Act
		string written = FindingsOf(builder);

		// Assert
		Assert.Equal(findings, written);
		Assert.Equal(change, ChangeOf(builder));
	}

	/// <summary>Verifies that every finding of these calls names the platform and the template as its key, on the template-engine seam, under the owner of the engine, with the severity and fixed text of its call.</summary>
	[Fact]
	public void Findings_OfTheSingleTemplateCalls_AreKeyedByThePlatformAndTheTemplateWithFixedText()
	{
		// Arrange
		TextExtractTemplateBuilder builder = Run("add");
		_ = builder.UpdateTemplate(OWNER, PLATFORM, "absent_one", _contentOne).RemoveTemplate(OWNER, PLATFORM, "absent_two").UpdateTemplate(OWNER, PLATFORM, TEMPLATE, $"textextract 1\n\n{SENTINEL}\n");

		// Act
		builder.Flush();
		using ServiceProvider provider = ((ServiceCollection)builder.Services).BuildServiceProvider();
		FeatureFinding[] findings = [.. provider.GetRequiredService<FeatureCatalog>().Findings];

		// Assert
		Assert.Equal(
			[
				new FeatureFinding("template-engine", "acme_os.absent_one", null, FeatureSeverity.Problem, "There was no template of this name for this platform in a template pack, so this call changed nothing.", "GoldBull.NetTiller.Templates.TextExtract"),
				new FeatureFinding("template-engine", "acme_os.absent_two", null, FeatureSeverity.Information, "No pack holds this template, so nothing changed; templates of a directory or a provider are not removed by this call.", "GoldBull.NetTiller.Templates.TextExtract"),
				new FeatureFinding("template-engine", "acme_os.show_one", null, FeatureSeverity.Problem, "The new content of the template has errors, so this call changed nothing.", "GoldBull.NetTiller.Templates.TextExtract"),
			],
			findings);
		Assert.DoesNotContain(findings, static finding => (finding.Key + finding.Text).Contains(SENTINEL, StringComparison.Ordinal));
	}

	/// <summary>Verifies that a pack that declares two platforms holds its templates for either of them, that the platform is compared ignoring case, and that a platform the pack does not declare finds no template.</summary>
	/// <param name="platform">The platform of the call.</param>
	/// <param name="expected">What is left of the template.</param>
	[Theory]
	[InlineData("acme_os", "one")]
	[InlineData("beta_os", "one")]
	[InlineData("ACME_OS", "one")]
	[InlineData("gamma_os", "none")]
	public void UpdateTemplate_ForThePlatformsOfThePack_IsComparedIgnoringCaseAndAppliesToThePack(string platform, string expected)
	{
		// Arrange
		TextExtractTemplateBuilder builder = NewBuilder();
		_ = builder.AddPack(OWNER, PackOf(null, "acme_os", "beta_os"));

		// Act
		_ = builder.UpdateTemplate(OWNER, platform, TEMPLATE, _contentOne);

		// Assert
		Assert.Equal(expected, ChangeOf(builder));
		Assert.Equal(expected == "one" ? string.Empty : "P", FindingsOf(builder));
	}

	/// <summary>Verifies that a template name is compared as it is written: a name that differs in case is another template, which no pack holds.</summary>
	[Fact]
	public void UpdateTemplate_WithANameThatDiffersInCase_FindsNoTemplate()
	{
		// Arrange
		TextExtractTemplateBuilder builder = Run("add");

		// Act
		_ = builder.UpdateTemplate(OWNER, PLATFORM, "SHOW_ONE", _contentOne);

		// Assert
		Assert.Equal("none", ChangeOf(builder));
		Assert.Equal("P", FindingsOf(builder));
	}

	/// <summary>Verifies that a pack the engine cannot read holds nothing, so an update of a template of such a pack is an update of an absent template.</summary>
	[Fact]
	public void UpdateTemplate_OfAPackInAnotherFormat_FindsNoTemplate()
	{
		// Arrange
		TextExtractTemplateBuilder builder = NewBuilder();
		CountingTemplateSource source = SourceOf();
		_ = builder.AddPack(OWNER, In("other-format", PACK_ID, source, [PLATFORM]));

		// Act
		_ = builder.UpdateTemplate(OWNER, PLATFORM, TEMPLATE, _contentOne);

		// Assert
		Assert.Equal("none", ChangeOf(builder));
		Assert.Equal("P", FindingsOf(builder));
		Assert.Equal(0, source.NameReads);
	}

	/// <summary>Verifies that every held pack that holds the template gets the change, and a pack that does not hold it does not.</summary>
	[Fact]
	public void UpdateTemplate_OfATemplateTwoPacksHold_ChangesBothAndLeavesAThirdAlone()
	{
		// Arrange
		TextExtractTemplateBuilder builder = NewBuilder();
		_ = builder
			.AddPack(OWNER, Pack("first-pack", SourceOf(), PLATFORM))
			.AddPack(OWNER, Pack("second-pack", SourceOf(), PLATFORM))
			.AddPack(OWNER, Pack("third-pack", Source(Catalog((PLATFORM, "show other", "show_other")), new Dictionary<string, string> { ["show_other"] = Identified("other") }), PLATFORM));

		// Act
		_ = builder.UpdateTemplate(OWNER, PLATFORM, TEMPLATE, _contentOne);

		// Assert
		Assert.Equal(["first-pack", "second-pack"], builder.Changes.Keys.Order(StringComparer.Ordinal));
		Assert.All(builder.Changes.Values, static changes => Assert.True(changes.TryGetContent(TEMPLATE, out string? content) && content == _contentOne));
	}

	/// <summary>Verifies that a pack that no call can touch is never read: the names of its source are not asked for, because the call is about another platform or another pack.</summary>
	[Fact]
	public void SingleTemplateCalls_DoNotReadThePacksThatDoNotDeclareThePlatform()
	{
		// Arrange
		CountingTemplateSource untouched = SourceOf();
		CountingTemplateSource touched = SourceOf();
		TextExtractTemplateBuilder builder = NewBuilder();
		_ = builder.AddPack(OWNER, Pack("untouched-pack", untouched, "beta_os")).AddPack(OWNER, Pack("touched-pack", touched, PLATFORM));

		// Act
		_ = builder.UpdateTemplate(OWNER, PLATFORM, TEMPLATE, _contentOne).RemoveTemplate(OWNER, PLATFORM, TEMPLATE);

		// Assert
		Assert.Equal(0, untouched.NameReads);
		Assert.Empty(untouched.Opened);
		Assert.True(touched.NameReads > 0);
		Assert.Empty(touched.Opened);
	}

	/// <summary>Verifies that a source that cannot list its names holds nothing: the call is an update of an absent template, nothing is thrown, and a later call reads the source again.</summary>
	[Fact]
	public void UpdateTemplate_WhenTheSourceCannotListItsNames_IsAnUpdateOfAnAbsentTemplate()
	{
		// Arrange
		CountingTemplateSource source = SourceOf();
		TextExtractTemplateBuilder builder = NewBuilder();
		_ = builder.AddPack(OWNER, PackOf(source));
		source.FailNextNameRead();

		// Act
		Exception? thrown = Record.Exception(() => builder.UpdateTemplate(OWNER, PLATFORM, TEMPLATE, _contentOne));
		_ = builder.UpdateTemplate(OWNER, PLATFORM, TEMPLATE, _contentTwo);

		// Assert
		Assert.Null(thrown);
		Assert.Equal("P", FindingsOf(builder));
		Assert.Equal("two", ChangeOf(builder));
	}

	/// <summary>Verifies that the changes that the builder hands over are a snapshot: a call after the snapshot was taken does not change it.</summary>
	[Fact]
	public void Changes_AreASnapshot_ThatLaterCallsDoNotChange()
	{
		// Arrange
		TextExtractTemplateBuilder builder = Run("add u1");
		IReadOnlyDictionary<string, PackChanges> snapshot = builder.Changes;

		// Act
		_ = builder.UpdateTemplate(OWNER, PLATFORM, TEMPLATE, _contentTwo).RemoveTemplate(OWNER, PLATFORM, TEMPLATE);

		// Assert
		Assert.True(snapshot[PACK_ID].TryGetContent(TEMPLATE, out string? content) && content == _contentOne);
		Assert.False(snapshot[PACK_ID].IsRemoved(TEMPLATE));
		Assert.Equal("removed", ChangeOf(builder));
	}

	/// <summary>
	/// Verifies what the builder hands over for a lookup by name: one entry for each source instance of the held packs that have a change, which holds for each name the change of the latest call, and a snapshot that later calls do not change.
	/// </summary>
	[Fact]
	public void ChangesByName_HoldTheLatestChangeOfEachNameForEachSourceInstance()
	{
		// Arrange
		CountingTemplateSource shared = Source(Catalog((PLATFORM, "show one", TEMPLATE)), new Dictionary<string, string> { [TEMPLATE] = Identified("base"), ["show_two"] = Identified("base") });
		CountingTemplateSource own = SourceOf();
		CountingTemplateSource untouched = SourceOf();
		TextExtractTemplateBuilder builder = NewBuilder();
		_ = builder
			.AddPack(OWNER, Pack("first-pack", shared, PLATFORM))
			.AddPack(OWNER, Pack("second-pack", shared, "beta_os"))
			.AddPack(OWNER, Pack("own-pack", own, "gamma_os"))
			.AddPack(OWNER, Pack("untouched-pack", untouched, "delta_os"))
			.UpdateTemplate(OWNER, "beta_os", TEMPLATE, _contentOne)
			.UpdateTemplate(OWNER, PLATFORM, TEMPLATE, _contentTwo)
			.RemoveTemplate(OWNER, "beta_os", "show_two")
			.UpdateTemplate(OWNER, "gamma_os", TEMPLATE, _contentOne);

		// Act
		IReadOnlyDictionary<ITemplateSource, PackChanges> byName = builder.ChangesByName;
		_ = builder.RemoveTemplate(OWNER, PLATFORM, TEMPLATE);

		// Assert
		Assert.Equal(2, byName.Count);
		Assert.True(byName[shared].TryGetContent(TEMPLATE, out string? content) && content == _contentTwo);
		Assert.True(byName[shared].IsRemoved("show_two"));
		Assert.True(byName[own].TryGetContent(TEMPLATE, out string? ownContent) && ownContent == _contentOne);
		Assert.False(byName.ContainsKey(untouched));
		Assert.True(builder.ChangesByName[shared].IsRemoved(TEMPLATE));
	}

	/// <summary>Verifies that a pack that is added again in a form that the engine cannot read, or without a source, keeps its changes and gives nothing to a lookup by name.</summary>
	/// <param name="format">The format of the variant of the pack that is added again.</param>
	/// <param name="withSource">Whether that variant has a source.</param>
	[Theory]
	[InlineData("acme-format", true)]
	[InlineData("textextract", false)]
	public void ChangesByName_OfAPackThatCanNoLongerBeRead_HoldNothing(string format, bool withSource)
	{
		// Arrange
		TextExtractTemplateBuilder builder = Run("add u1");
		_ = builder.AddPack(OWNER, new TemplatePack(PACK_ID, [PLATFORM], [new TemplateVariant(format, 1, withSource ? SourceOf() : null!)]));

		// Act
		IReadOnlyDictionary<ITemplateSource, PackChanges> byName = builder.ChangesByName;

		// Assert
		Assert.Empty(byName);
		Assert.Equal("one", ChangeOf(builder));
	}

	/// <summary>Verifies that the content of an update is kept in the operations of the builder for the record, and in no finding, key or message that the calls produce.</summary>
	[Fact]
	public void UpdateTemplate_KeepsTheContentInTheRecordOfTheCallAndNowhereElse()
	{
		// Arrange
		TextExtractTemplateBuilder builder = NewBuilder();
		string content = $"textextract 1\n\n{SENTINEL}\n";

		// Act
		_ = builder.AddPack(OWNER, PackOf()).UpdateTemplate(OWNER, PLATFORM, "absent_one", content).UpdateTemplate(OWNER, PLATFORM, TEMPLATE, content);
		builder.Flush();
		using ServiceProvider provider = ((ServiceCollection)builder.Services).BuildServiceProvider();
		FeatureFinding[] findings = [.. provider.GetRequiredService<FeatureCatalog>().Findings];

		// Assert
		Assert.Equal(content, builder.Operations[^1].Content);
		Assert.Equal(2, findings.Length);
		Assert.DoesNotContain(findings, finding => (finding.Seam + finding.Key + finding.Text + finding.Owner).Contains(SENTINEL, StringComparison.Ordinal));
	}

	/// <summary>Verifies that a call about a template that no pack holds, with content that has errors too, is reported as the absent template, which is what is wrong first: the fixed text and the severity of the absent update.</summary>
	[Fact]
	public void UpdateTemplate_OfAnAbsentTemplateWithBrokenContent_IsReportedAsAbsent()
	{
		// Arrange
		TextExtractTemplateBuilder builder = Run("add");

		// Act
		_ = builder.UpdateTemplate(OWNER, PLATFORM, "absent_one", $"textextract 1\n\n{SENTINEL}\n");
		builder.Flush();
		using ServiceProvider provider = ((ServiceCollection)builder.Services).BuildServiceProvider();

		// Assert
		FeatureFinding finding = Assert.Single(provider.GetRequiredService<FeatureCatalog>().Findings);
		Assert.Equal(FeatureSeverity.Problem, finding.Severity);
		Assert.Equal("There was no template of this name for this platform in a template pack, so this call changed nothing.", finding.Text);
	}

	/// <summary>Verifies the failures of a source that cannot list its names, one for each kind of exception that a source documents for an unusable source: the pack holds nothing, the call is an update of an absent template, and nothing is thrown.</summary>
	/// <param name="failure">The kind of the exception: io, unauthorized or invalid.</param>
	[Theory]
	[InlineData("io")]
	[InlineData("unauthorized")]
	[InlineData("invalid")]
	public void UpdateTemplate_WhenTheNamesOfTheSourceFailWithAnUnusableSourceException_IsAnUpdateOfAnAbsentTemplate(string failure)
	{
		// Arrange
		TextExtractTemplateBuilder builder = NewBuilder();
		_ = builder.AddPack(OWNER, Pack(PACK_ID, new FailingNamesSource(FailureOf(failure)), PLATFORM));

		// Act
		Exception? thrown = Record.Exception(() => builder.UpdateTemplate(OWNER, PLATFORM, TEMPLATE, _contentOne));

		// Assert
		Assert.Null(thrown);
		Assert.Equal("P", FindingsOf(builder));
		Assert.Equal("none", ChangeOf(builder));
	}

	/// <summary>Verifies that any other exception of a source is not swallowed: it leaves the call, and nothing is recorded as a change or as a finding.</summary>
	[Fact]
	public void UpdateTemplate_WhenTheNamesOfTheSourceFailWithAnotherException_ThrowsIt()
	{
		// Arrange
		TextExtractTemplateBuilder builder = NewBuilder();
		_ = builder.AddPack(OWNER, Pack(PACK_ID, new FailingNamesSource(new NotSupportedException("The source cannot list names.")), PLATFORM));

		// Act & Assert
		_ = Assert.Throws<NotSupportedException>(() => builder.UpdateTemplate(OWNER, PLATFORM, TEMPLATE, _contentOne));
		Assert.Equal(string.Empty, FindingsOf(builder));
		Assert.Equal("none", ChangeOf(builder));
	}

	/// <summary>Verifies that two packs whose ids differ only in case are two packs for the changes: both hold the template, each keeps a change of its own, and their ids are kept apart.</summary>
	[Fact]
	public void UpdateTemplate_OfTwoPacksWhoseIdsDifferOnlyInCase_ChangesBothAndKeepsTheirIdsApart()
	{
		// Arrange
		TextExtractTemplateBuilder builder = NewBuilder();
		_ = builder.AddPack(OWNER, Pack("Acme-Pack", SourceOf(), PLATFORM)).AddPack(OWNER, Pack("acme-pack", SourceOf(), PLATFORM));

		// Act
		_ = builder.UpdateTemplate(OWNER, PLATFORM, TEMPLATE, _contentOne);

		// Assert
		Assert.Equal(["Acme-Pack", "acme-pack"], builder.Changes.Keys.Order(StringComparer.Ordinal));
		Assert.All(builder.Changes.Values, static changes => Assert.True(changes.TryGetContent(TEMPLATE, out string? content) && content == _contentOne));
	}

	/// <summary>Verifies that two templates whose names differ only in case are two templates for the changes: an update of the one and a removal of the other leave one change each.</summary>
	[Fact]
	public void SingleTemplateCalls_OnNamesThatDifferOnlyInCase_LeaveTwoChanges()
	{
		// Arrange
		CountingTemplateSource source = Source(Catalog((PLATFORM, "show one", TEMPLATE)), new Dictionary<string, string> { [TEMPLATE] = Identified("lower"), ["SHOW_ONE"] = Identified("upper") });
		TextExtractTemplateBuilder builder = NewBuilder();
		_ = builder.AddPack(OWNER, PackOf(source));

		// Act
		_ = builder.UpdateTemplate(OWNER, PLATFORM, TEMPLATE, _contentOne).RemoveTemplate(OWNER, PLATFORM, "SHOW_ONE");

		// Assert
		PackChanges changes = builder.Changes[PACK_ID];
		Assert.True(changes.TryGetContent(TEMPLATE, out string? content) && content == _contentOne);
		Assert.False(changes.IsRemoved(TEMPLATE));
		Assert.True(changes.IsRemoved("SHOW_ONE"));
		Assert.Equal(string.Empty, FindingsOf(builder));
	}

	/// <summary>Verifies that a pack that is added after an update does not receive it, although it holds the same template: the update was made against the packs held when it was called.</summary>
	[Fact]
	public void AddPack_AfterAnUpdate_TheLaterPackDoesNotReceiveTheUpdate()
	{
		// Arrange
		TextExtractTemplateBuilder builder = Run("add u1");

		// Act
		_ = builder.AddPack(OWNER, Pack("late-pack", SourceOf(), PLATFORM));

		// Assert
		Assert.Equal([PACK_ID], builder.Changes.Keys);
		Assert.Equal("one", ChangeOf(builder));
	}

	/// <summary>Verifies the keys of the findings about templates with long names: a text of at most 64 characters is the key as it is, a longer one is cut to 55 characters and ends in a hyphen and the fingerprint of the whole text, so that two real names of the bundle that share their first 64 characters keep two keys. The fingerprints are written as literals.</summary>
	[Fact]
	public void Findings_AboutTemplatesWithLongNames_KeepTheNamesApartByAFingerprint()
	{
		// Arrange
		TextExtractTemplateBuilder builder = NewBuilder();
		string platform = "mikrotik_routeros";

		// Act
		_ = builder
			.RemoveTemplate(OWNER, platform, "mikrotik_routeros_routing_bgp_peer_print_status_without-paging")
			.RemoveTemplate(OWNER, platform, "mikrotik_routeros_routing_bgp_peer_print_status")
			.RemoveTemplate(OWNER, "cisco_ios", "cisco_ios_show_version");
		builder.Flush();
		using ServiceProvider provider = ((ServiceCollection)builder.Services).BuildServiceProvider();
		string[] keys = [.. provider.GetRequiredService<FeatureCatalog>().Findings.Select(static finding => finding.Key)];

		// Assert
		Assert.Equal(
			[
				"mikrotik_routeros.mikrotik_routeros_routing_bgp_peer_pr-240512c1",
				"mikrotik_routeros.mikrotik_routeros_routing_bgp_peer_pr-86843b59",
				"cisco_ios.cisco_ios_show_version",
			],
			keys);
		Assert.All(keys, static key => Assert.True(key.Length <= 64));
	}

	/// <summary>Verifies that the text of an operation, as the record prints it, never holds the content of an update: a canary in the content is not in the text of an update, which says that the content is not printed, nor in the text of a removal.</summary>
	[Fact]
	public void TemplateOperation_ToString_NeverPrintsTheContent()
	{
		// Arrange
		string canary = "CANARYCONTENT";
		TextExtractTemplateBuilder builder = Run("add");

		// Act
		_ = builder.UpdateTemplate(OWNER, PLATFORM, TEMPLATE, $"textextract 1\n\nfield NAME `\\S+`\n\nstate Start\n\tmatch `{canary}` then emit\n").RemoveTemplate(OWNER, PLATFORM, TEMPLATE);
		string update = builder.Operations[^2].ToString();
		string removal = builder.Operations[^1].ToString();

		// Assert
		Assert.DoesNotContain(canary, update, StringComparison.Ordinal);
		Assert.Contains("Content = <not printed>", update, StringComparison.Ordinal);
		Assert.Contains("Kind = UpdateTemplate", update, StringComparison.Ordinal);
		Assert.DoesNotContain(canary, removal, StringComparison.Ordinal);
		Assert.Contains("Content = null", removal, StringComparison.Ordinal);
		Assert.Contains("TemplateName = show_one", removal, StringComparison.Ordinal);
	}

	private static Exception FailureOf(string failure) => failure switch
	{
		"io" => new IOException("The names cannot be read."),
		"unauthorized" => new UnauthorizedAccessException("The names cannot be read."),
		"invalid" => new InvalidOperationException("The names cannot be read."),
		_ => throw new ArgumentOutOfRangeException(nameof(failure), failure, "The kind of exception is not written."),
	};

	// A source whose names cannot be listed: it throws the exception it was given.
	private sealed class FailingNamesSource(Exception failure) : ITemplateSource
	{
		public IReadOnlyCollection<string> Names => throw failure;

		public Stream Open(string name) => throw new FileNotFoundException("The source holds no resource of that name.", name);
	}
}
