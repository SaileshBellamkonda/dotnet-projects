// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

/// <summary>
/// Tests of the builder that TextExtract hands to the templates callback of its verb: it reads one format, records the four operations in call order, applies each of them to the packs it holds, and reports a call that finds nothing to
/// change instead of ignoring it. The call order of the single-template operations and the changes they leave are in <see cref="TextExtractTemplateBuilderChangesTests"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TextExtractTemplateBuilderTests
{
	private const string OWNER = "Contoso.Templates";
	private const string ENGINE_OWNER = "GoldBull.NetTiller.Templates.TextExtract";
	private const string SEAM = "template-engine";

	private static TextExtractTemplateBuilder BuilderOf(ServiceCollection services, string? name = null) => new(services, name);

	private static List<FeatureFinding> FindingsOf(ServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return [.. provider.GetService<FeatureCatalog>()?.Findings ?? []];
	}

	// The builder holds its findings back until the verb flushes them, once the engine is registered: this does what the verb does.
	private static List<FeatureFinding> FlushedFindingsOf(TextExtractTemplateBuilder builder)
	{
		builder.Flush();
		return FindingsOf((ServiceCollection)builder.Services);
	}

	/// <summary>Verifies that the builder reads the one content format of TextExtract, written as a literal.</summary>
	[Fact]
	public void ReadableFormats_AreTheTextExtractFormatOnly()
	{
		// Arrange
		TextExtractTemplateBuilder builder = BuilderOf([]);

		// Act
		IReadOnlyCollection<string> formats = builder.ReadableFormats;

		// Assert
		Assert.Equal(["textextract"], formats);
	}

	/// <summary>Verifies that the builder is the scope of the credential domain it was made for.</summary>
	[Fact]
	public void Builder_KeepsTheServicesAndTheNameItWasMadeFor()
	{
		// Arrange
		ServiceCollection services = [];

		// Act
		TextExtractTemplateBuilder named = BuilderOf(services, "lab");
		TextExtractTemplateBuilder unnamed = BuilderOf(services);

		// Assert
		Assert.Same(services, named.Services);
		Assert.Equal("lab", named.Name);
		Assert.Null(unnamed.Name);
	}

	/// <summary>Verifies that packs are held in the order they were added.</summary>
	[Fact]
	public void AddPack_HoldsThePacksInCallOrder()
	{
		// Arrange
		TextExtractTemplateBuilder builder = BuilderOf([]);
		TemplatePack first = EnginePacks.Readable("first-pack", "acme_os");
		TemplatePack second = EnginePacks.Readable("second-pack", "beta_os");

		// Act
		_ = builder.AddPack(OWNER, first).AddPack(OWNER, second);

		// Assert
		Assert.Equal([first, second], builder.Packs);
	}

	/// <summary>Verifies that a pack id that is held already holds one pack: the later pack takes the place of the earlier one and keeps its position.</summary>
	[Fact]
	public void AddPack_WithAHeldPackId_HoldsOnePackAndTheLaterOneWins()
	{
		// Arrange
		TextExtractTemplateBuilder builder = BuilderOf([]);
		TemplatePack early = EnginePacks.Readable("same-pack", "acme_os");
		TemplatePack other = EnginePacks.Readable("other-pack", "beta_os");
		TemplatePack late = EnginePacks.Readable("same-pack", "gamma_os");

		// Act
		_ = builder.AddPack(OWNER, early).AddPack(OWNER, other).AddPack(OWNER, late);

		// Assert
		Assert.Equal([late, other], builder.Packs);
	}

	/// <summary>Verifies that adding the very same pack twice holds it once.</summary>
	[Fact]
	public void AddPack_TheSamePackTwice_HoldsItOnce()
	{
		// Arrange
		TextExtractTemplateBuilder builder = BuilderOf([]);
		TemplatePack pack = EnginePacks.Readable("some-pack", "acme_os");

		// Act
		_ = builder.AddPack(OWNER, pack).AddPack(OWNER, pack);

		// Assert
		Assert.Same(pack, Assert.Single(builder.Packs));
	}

	/// <summary>Verifies that two pack ids that differ only in case are two packs: the id is compared as it is written.</summary>
	[Fact]
	public void AddPack_WithIdsThatDifferInCase_HoldsTwoPacks()
	{
		// Arrange
		TextExtractTemplateBuilder builder = BuilderOf([]);

		// Act
		_ = builder.AddPack(OWNER, EnginePacks.Readable("Some-Pack", "acme_os")).AddPack(OWNER, EnginePacks.Readable("some-pack", "acme_os"));

		// Assert
		Assert.Equal(["Some-Pack", "some-pack"], builder.Packs.Select(static pack => pack.Id));
	}

	/// <summary>Verifies that removing a held pack takes it out and leaves the others in their order.</summary>
	[Fact]
	public void RemovePack_OfAHeldPack_TakesItOut()
	{
		// Arrange
		TextExtractTemplateBuilder builder = BuilderOf([]);
		TemplatePack first = EnginePacks.Readable("first-pack", "acme_os");
		TemplatePack second = EnginePacks.Readable("second-pack", "beta_os");
		TemplatePack third = EnginePacks.Readable("third-pack", "gamma_os");
		_ = builder.AddPack(OWNER, first).AddPack(OWNER, second).AddPack(OWNER, third);

		// Act
		_ = builder.RemovePack(OWNER, "second-pack");

		// Assert
		Assert.Equal([first, third], builder.Packs);
		Assert.Empty(FindingsOfBuilder(builder));
	}

	/// <summary>Verifies that a pack id is compared as it is written: removing an id that differs in case removes nothing and reports the pack as absent.</summary>
	[Fact]
	public void RemovePack_WithAnIdThatDiffersInCase_RemovesNothingAndReportsIt()
	{
		// Arrange
		ServiceCollection services = [];
		TextExtractTemplateBuilder builder = BuilderOf(services);
		TemplatePack held = EnginePacks.Readable("Some-Pack", "acme_os");

		// Act
		_ = builder.AddPack(OWNER, held).RemovePack(OWNER, "some-pack");

		// Assert
		Assert.Same(held, Assert.Single(builder.Packs));
		FeatureFinding finding = Assert.Single(FlushedFindingsOf(builder));
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal("some-pack", finding.Key);
	}

	/// <summary>Verifies that removing a pack that is not held changes nothing and says so as information, with fixed text, on the template-engine seam, under the owner of the engine.</summary>
	[Fact]
	public void RemovePack_OfAnAbsentPack_ReportsInformationAndKeepsThePacks()
	{
		// Arrange
		ServiceCollection services = [];
		TextExtractTemplateBuilder builder = BuilderOf(services);
		TemplatePack held = EnginePacks.Readable("held-pack", "acme_os");
		_ = builder.AddPack(OWNER, held);

		// Act
		_ = builder.RemovePack(OWNER, "ghost-pack");

		// Assert
		Assert.Same(held, Assert.Single(builder.Packs));
		FeatureFinding finding = Assert.Single(FlushedFindingsOf(builder));
		Assert.Equal(new FeatureFinding(SEAM, "ghost-pack", null, FeatureSeverity.Information, "There was no pack with this id to remove, so this call changed nothing.", ENGINE_OWNER), finding);
	}

	/// <summary>Verifies that the findings of the operations are held back until the verb flushes them, once the engine is registered, so that a call that is refused leaves nothing in the log, and are then written once, in call order.</summary>
	[Fact]
	public void Findings_AreHeldBackUntilFlushed_AndWrittenOnceInCallOrder()
	{
		// Arrange
		ServiceCollection services = [];
		TextExtractTemplateBuilder builder = BuilderOf(services);

		// Act
		_ = builder.RemovePack(OWNER, "ghost-pack").UpdateTemplate(OWNER, "acme_os", "show_version", "content").RemoveTemplate(OWNER, "acme_os", "show_version");
		int before = FindingsOf(services).Count;
		builder.Flush();
		builder.Flush();

		// Assert
		Assert.Equal(0, before);
		Assert.Equal(["ghost-pack", "acme_os.show_version", "acme_os.show_version"], FindingsOf(services).Select(static finding => finding.Key));
		Assert.Equal([FeatureSeverity.Information, FeatureSeverity.Problem, FeatureSeverity.Information], FindingsOf(services).Select(static finding => finding.Severity));
	}

	/// <summary>Gets the rows of the theory about the id of an absent pack that does not follow the name grammar: the id, and the key that the finding gets.</summary>
	/// <returns>One row for an id with characters outside the grammar and one for an id that is longer than a key can be.</returns>
	public static TheoryData<string, string> AbsentPackIds() => new() { { "not a valid id!", "not_a_valid_id_" }, { new string('p', 70), new string('p', 64) } };

	/// <summary>Verifies that removing an absent pack whose id is outside the name grammar, or longer than a key can be, does not throw, and reports the information with a key that the record helper accepts.</summary>
	/// <param name="packId">The id of the pack that is not held.</param>
	/// <param name="key">The key that the finding gets: the id with its characters outside the grammar replaced, cut to 64 characters.</param>
	[Theory]
	[MemberData(nameof(AbsentPackIds))]
	public void RemovePack_OfAnAbsentPackWhoseIdIsOutsideTheNameGrammarOrTooLong_ReportsWithAValidKey(string packId, string key)
	{
		// Arrange
		ServiceCollection services = [];
		TextExtractTemplateBuilder builder = BuilderOf(services);

		// Act
		Exception? thrown = Record.Exception(() => builder.RemovePack(OWNER, packId));
		FeatureFinding finding = Assert.Single(FlushedFindingsOf(builder));

		// Assert
		Assert.Null(thrown);
		Assert.Equal(key, finding.Key);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
	}

	/// <summary>Verifies that a pack that was removed again leaves no pack, and that both calls are recorded.</summary>
	[Fact]
	public void RemovePack_AfterAddPack_LeavesNoPackAndRecordsBothCalls()
	{
		// Arrange
		TextExtractTemplateBuilder builder = BuilderOf([]);
		TemplatePack pack = EnginePacks.Readable("some-pack", "acme_os");

		// Act
		_ = builder.AddPack(OWNER, pack).RemovePack(OWNER, "some-pack");

		// Assert
		Assert.Empty(builder.Packs);
		Assert.Equal(
			[
				new TemplateOperation(TemplateOperationKind.AddPack, OWNER, pack, null, null, null, null),
				new TemplateOperation(TemplateOperationKind.RemovePack, OWNER, null, "some-pack", null, null, null),
			],
			builder.Operations);
	}

	/// <summary>Verifies that updating a template that no held pack holds is recorded, applies nothing, and is a problem with fixed text that names the template and never repeats the content.</summary>
	[Fact]
	public void UpdateTemplate_OfATemplateNoPackHolds_IsRecordedNotApplied_AndIsAProblemThatNamesTheTemplate()
	{
		// Arrange
		ServiceCollection services = [];
		TextExtractTemplateBuilder builder = BuilderOf(services);
		TemplatePack held = EnginePacks.Readable("held-pack", "acme_os");
		_ = builder.AddPack(OWNER, held);

		// Act
		_ = builder.UpdateTemplate(OWNER, "cisco_ios", "show_version", "SECRET-CONTENT");

		// Assert
		Assert.Same(held, Assert.Single(builder.Packs));
		Assert.Equal(new TemplateOperation(TemplateOperationKind.UpdateTemplate, OWNER, null, null, "cisco_ios", "show_version", "SECRET-CONTENT"), builder.Operations[^1]);
		FeatureFinding finding = Assert.Single(FlushedFindingsOf(builder));
		Assert.Equal(new FeatureFinding(SEAM, "cisco_ios.show_version", null, FeatureSeverity.Problem, "There was no template of this name for this platform in a template pack, so this call changed nothing.", ENGINE_OWNER), finding);
		Assert.DoesNotContain("SECRET", finding.Key + finding.Text, StringComparison.Ordinal);
		Assert.Empty(builder.Changes);
	}

	/// <summary>Verifies that removing a template that no held pack holds is recorded, applies nothing, and is information with fixed text that names the template.</summary>
	[Fact]
	public void RemoveTemplate_OfATemplateNoPackHolds_IsRecordedNotApplied_AndIsInformationThatNamesTheTemplate()
	{
		// Arrange
		ServiceCollection services = [];
		TextExtractTemplateBuilder builder = BuilderOf(services);
		TemplatePack held = EnginePacks.Readable("held-pack", "acme_os");
		_ = builder.AddPack(OWNER, held);

		// Act
		_ = builder.RemoveTemplate(OWNER, "cisco_ios", "show_version");

		// Assert
		Assert.Same(held, Assert.Single(builder.Packs));
		Assert.Equal(new TemplateOperation(TemplateOperationKind.RemoveTemplate, OWNER, null, null, "cisco_ios", "show_version", null), builder.Operations[^1]);
		FeatureFinding finding = Assert.Single(FlushedFindingsOf(builder));
		Assert.Equal(new FeatureFinding(SEAM, "cisco_ios.show_version", null, FeatureSeverity.Information, "No pack holds this template, so nothing changed; templates of a directory or a provider are not removed by this call.", ENGINE_OWNER), finding);
		Assert.Empty(builder.Changes);
	}

	/// <summary>Verifies that a platform or a template name outside the name grammar still gives a finding with a valid key: the characters outside the grammar become underscores.</summary>
	[Fact]
	public void UpdateTemplate_WithNamesOutsideTheGrammar_ReportsWithAValidKey()
	{
		// Arrange
		ServiceCollection services = [];
		TextExtractTemplateBuilder builder = BuilderOf(services);

		// Act
		_ = builder.UpdateTemplate(OWNER, "acme os", "show/version", "content");

		// Assert
		Assert.Equal("acme_os.show_version", Assert.Single(FlushedFindingsOf(builder)).Key);
	}

	/// <summary>Verifies that the key of the finding of a long platform and template name is cut to 64 characters, from the start, and ends in a hyphen and the fingerprint of the whole text, written as a literal.</summary>
	[Fact]
	public void RemoveTemplate_WithALongName_CutsTheKeyTo64CharactersAndEndsItInAFingerprint()
	{
		// Arrange
		ServiceCollection services = [];
		TextExtractTemplateBuilder builder = BuilderOf(services);
		string platform = new('p', 40);
		string template = new('t', 40);

		// Act
		_ = builder.RemoveTemplate(OWNER, platform, template);

		// Assert
		Assert.Equal(new string('p', 40) + "." + new string('t', 14) + "-98a09724", Assert.Single(FlushedFindingsOf(builder)).Key);
	}

	/// <summary>Verifies that a finding is written for every call, so two removals of the same template are two findings.</summary>
	[Fact]
	public void RemoveTemplate_CalledTwice_ReportsTwice()
	{
		// Arrange
		ServiceCollection services = [];
		TextExtractTemplateBuilder builder = BuilderOf(services);

		// Act
		_ = builder.RemoveTemplate(OWNER, "cisco_ios", "show_version").RemoveTemplate(OWNER, "cisco_ios", "show_version");

		// Assert
		Assert.Equal(2, FlushedFindingsOf(builder).Count);
	}

	/// <summary>Verifies that all four operations are recorded in the order they were called, with the arguments of each call.</summary>
	[Fact]
	public void Operations_AreRecordedInCallOrder_WithTheirArguments()
	{
		// Arrange
		TextExtractTemplateBuilder builder = BuilderOf([]);
		TemplatePack pack = EnginePacks.Readable("some-pack", "acme_os");

		// Act
		_ = builder
			.AddPack(OWNER, pack)
			.UpdateTemplate("Contoso.Other", "acme_os", "show_one", "text one")
			.RemoveTemplate(OWNER, "acme_os", "show_two")
			.RemovePack(OWNER, "some-pack");

		// Assert
		Assert.Equal(
			[
				new TemplateOperation(TemplateOperationKind.AddPack, OWNER, pack, null, null, null, null),
				new TemplateOperation(TemplateOperationKind.UpdateTemplate, "Contoso.Other", null, null, "acme_os", "show_one", "text one"),
				new TemplateOperation(TemplateOperationKind.RemoveTemplate, OWNER, null, null, "acme_os", "show_two", null),
				new TemplateOperation(TemplateOperationKind.RemovePack, OWNER, null, "some-pack", null, null, null),
			],
			builder.Operations);
	}

	/// <summary>Verifies that every operation returns the builder it was called on, so calls chain.</summary>
	[Fact]
	public void EveryOperation_ReturnsTheSameBuilder()
	{
		// Arrange
		TextExtractTemplateBuilder builder = BuilderOf([]);

		// Act & Assert
		Assert.Same(builder, builder.AddPack(OWNER, EnginePacks.Readable("some-pack", "acme_os")));
		Assert.Same(builder, builder.RemovePack(OWNER, "some-pack"));
		Assert.Same(builder, builder.UpdateTemplate(OWNER, "acme_os", "show_one", "text"));
		Assert.Same(builder, builder.RemoveTemplate(OWNER, "acme_os", "show_one"));
	}

	/// <summary>Verifies that a call with a missing argument is refused before anything is recorded, with the exception that names the argument.</summary>
	[Fact]
	public void Operations_WithAMissingArgument_Throw_AndRecordNothing()
	{
		// Arrange
		TextExtractTemplateBuilder builder = BuilderOf([]);
		TemplatePack pack = EnginePacks.Readable("some-pack", "acme_os");

		// Act & Assert
		Assert.Equal("owner", Assert.Throws<ArgumentNullException>(() => builder.AddPack(null!, pack)).ParamName);
		Assert.Equal("pack", Assert.Throws<ArgumentNullException>(() => builder.AddPack(OWNER, null!)).ParamName);
		Assert.Equal("owner", Assert.Throws<ArgumentNullException>(() => builder.RemovePack(null!, "some-pack")).ParamName);
		Assert.Equal("packId", Assert.Throws<ArgumentNullException>(() => builder.RemovePack(OWNER, null!)).ParamName);
		Assert.Equal("owner", Assert.Throws<ArgumentNullException>(() => builder.UpdateTemplate(null!, "acme_os", "show_one", "text")).ParamName);
		Assert.Equal("platform", Assert.Throws<ArgumentNullException>(() => builder.UpdateTemplate(OWNER, null!, "show_one", "text")).ParamName);
		Assert.Equal("templateName", Assert.Throws<ArgumentNullException>(() => builder.UpdateTemplate(OWNER, "acme_os", null!, "text")).ParamName);
		Assert.Equal("content", Assert.Throws<ArgumentNullException>(() => builder.UpdateTemplate(OWNER, "acme_os", "show_one", null!)).ParamName);
		Assert.Equal("owner", Assert.Throws<ArgumentNullException>(() => builder.RemoveTemplate(null!, "acme_os", "show_one")).ParamName);
		Assert.Equal("platform", Assert.Throws<ArgumentNullException>(() => builder.RemoveTemplate(OWNER, null!, "show_one")).ParamName);
		Assert.Equal("templateName", Assert.Throws<ArgumentNullException>(() => builder.RemoveTemplate(OWNER, "acme_os", null!)).ParamName);
		Assert.Empty(builder.Operations);
	}

	/// <summary>Verifies that an owner outside the name grammar and a blank pack id, platform or template name are refused as the interface documents, and that nothing is recorded.</summary>
	[Fact]
	public void Operations_WithAnInvalidOrBlankArgument_Throw_AndRecordNothing()
	{
		// Arrange
		TextExtractTemplateBuilder builder = BuilderOf([]);
		TemplatePack pack = EnginePacks.Readable("some-pack", "acme_os");

		// Act & Assert
		Assert.Equal("owner", Assert.Throws<ArgumentException>(() => builder.AddPack("not a valid owner", pack)).ParamName);
		Assert.Equal("owner", Assert.Throws<ArgumentException>(() => builder.RemovePack("not a valid owner", "some-pack")).ParamName);
		Assert.Equal("owner", Assert.Throws<ArgumentException>(() => builder.UpdateTemplate("not a valid owner", "acme_os", "show_one", "text")).ParamName);
		Assert.Equal("owner", Assert.Throws<ArgumentException>(() => builder.RemoveTemplate("not a valid owner", "acme_os", "show_one")).ParamName);
		Assert.Equal("packId", Assert.Throws<ArgumentException>(() => builder.RemovePack(OWNER, " ")).ParamName);
		Assert.Equal("platform", Assert.Throws<ArgumentException>(() => builder.UpdateTemplate(OWNER, "", "show_one", "text")).ParamName);
		Assert.Equal("templateName", Assert.Throws<ArgumentException>(() => builder.UpdateTemplate(OWNER, "acme_os", " ", "text")).ParamName);
		Assert.Equal("platform", Assert.Throws<ArgumentException>(() => builder.RemoveTemplate(OWNER, " ", "show_one")).ParamName);
		Assert.Equal("templateName", Assert.Throws<ArgumentException>(() => builder.RemoveTemplate(OWNER, "acme_os", "")).ParamName);
		Assert.Empty(builder.Operations);
		Assert.Empty(builder.Packs);
	}

	// The builder writes its findings to the service collection it was made for; a builder that was made for no findings reads an empty log.
	private static List<FeatureFinding> FindingsOfBuilder(TextExtractTemplateBuilder builder) => FlushedFindingsOf(builder);
}
