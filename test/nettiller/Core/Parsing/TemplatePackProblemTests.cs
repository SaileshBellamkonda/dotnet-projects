// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the check that a pack the engine cannot read is a start-up problem and not a silent no-op: it names the pack and the platform, it fails the validation of the options, and it is written for every platform that the
/// engine has no content of its own for.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplatePackProblemTests
{
	private const string OWNER = "Contoso.Engine";

	// The fixed text of the problem and the seam it is written on, written out here so that a change of the wording is a deliberate change of this test.
	private const string SEAM = "template-pack";

	private const string TEXT = "The pack has no variant in a format that the engine reads, and the engine has no content of its own for the platform, so nothing is served for the platform. Add a variant in a format the engine reads, or use an engine that reads the format of the pack.";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static TemplatePack PackOf(string id, string[] platforms, params IReadOnlyList<string> formats) =>
		new(id, platforms, [.. formats.Select(static format => new TemplateVariant(format, 1, new TestTemplateSource("a.template")))]);

	private static TemplateEngineRegistration EngineOf(params IReadOnlyList<string> platforms) => new("alpha-format", platforms, OWNER, static _ => new NamedParser("alpha"));

	private static (ServiceProvider Provider, List<FeatureFinding> Problems) Register(TemplateEngineRegistration engine, params IReadOnlyList<TemplatePack> packs)
	{
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		engine.AddTo(new TestTemplatesBuilder(services, null, "alpha-format"), packs);
		ServiceProvider provider = services.BuildServiceProvider();
		List<FeatureFinding> findings = [.. provider.GetRequiredService<FeatureCatalog>().Findings.Where(static finding => finding.Seam == SEAM)];
		return (provider, findings);
	}

	/// <summary>
	/// Verifies that a pack without a variant in a format the engine reads is a problem with fixed text that names the pack and the platform, that the problem fails the validation of the options with the message that
	/// names them, and that the engine is registered all the same.
	/// </summary>
	[Fact]
	public void AddTo_WithAPackNoVariantOfWhichIsRead_ReportsAProblemThatNamesThePackAndThePlatform()
	{
		// Arrange & Act
		(ServiceProvider provider, List<FeatureFinding> problems) = Register(EngineOf("alpha_os"), PackOf("beta-pack", ["beta_os"], "beta-format"));
		using ServiceProvider container = provider;
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		// Assert
		Assert.Equal(new FeatureFinding("template-pack", "beta-pack.alpha-format.beta_os", null, FeatureSeverity.Problem, TEXT, "GoldBull.NetTiller.Core"), Assert.Single(problems));
		Assert.Equal(
			["NetTiller feature problem on the seam 'template-pack' (key 'beta-pack.alpha-format.beta_os'): " + TEXT],
			failure.Failures);
		_ = Assert.Single(provider.GetServices<TemplateEngineRegistration>());
	}

	/// <summary>
	/// Verifies, on a real host that is started, that a pack the engine cannot read fails the start with the message of the problem (the validation that <c>ValidateOnStart</c> runs), and that the same engine with a pack it reads starts.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task AddTo_WithAPackNoVariantOfWhichIsRead_FailsTheStartOfARealHost_AndAReadablePackStartsIt()
	{
		// Arrange
		using IHost unreadable = Host.CreateDefaultBuilder().ConfigureServices(static (context, services) =>
		{
			_ = services.AddNetTiller();
			EngineOf("alpha_os").AddTo(new TestTemplatesBuilder(services, null, "alpha-format"), [PackOf("beta-pack", ["beta_os"], "beta-format")]);
		}).Build();
		using IHost readable = Host.CreateDefaultBuilder().ConfigureServices(static (context, services) =>
		{
			_ = services.AddNetTiller();
			EngineOf("alpha_os").AddTo(new TestTemplatesBuilder(services, null, "alpha-format"), [PackOf("beta-pack", ["beta_os"], "alpha-format")]);
		}).Build();

		// Act
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(async () => await unreadable.StartAsync(Ct));
		await readable.StartAsync(Ct);
		await readable.StopAsync(Ct);

		// Assert
		Assert.Equal(["NetTiller feature problem on the seam 'template-pack' (key 'beta-pack.alpha-format.beta_os'): " + TEXT], failure.Failures);
		Assert.Empty(readable.Services.GetRequiredService<FeatureCatalog>().Findings);
	}

	/// <summary>
	/// Verifies that a pack with a variant in a format the engine reads is no problem, and leaves the options valid.
	/// </summary>
	[Fact]
	public void AddTo_WithAPackOneVariantOfWhichIsRead_ReportsNothing()
	{
		// Arrange & Act
		(ServiceProvider provider, List<FeatureFinding> problems) = Register(EngineOf("alpha_os"), PackOf("alpha-pack", ["alpha_os"], "alpha-format"));
		using ServiceProvider container = provider;

		// Assert
		Assert.Empty(problems);
		Assert.NotNull(provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
	}

	/// <summary>
	/// Verifies that the formats are compared ignoring case.
	/// </summary>
	[Fact]
	public void AddTo_ComparesTheFormatOfAVariantIgnoringCase()
	{
		// Arrange & Act
		(ServiceProvider provider, List<FeatureFinding> problems) = Register(EngineOf("alpha_os"), PackOf("beta-pack", ["beta_os"], "ALPHA-Format"));
		using ServiceProvider container = provider;

		// Assert
		Assert.Empty(problems);
	}

	/// <summary>
	/// Verifies that one variant that is read is enough, wherever it is in the list of the variants of the pack.
	/// </summary>
	[Fact]
	public void AddTo_WithSeveralVariants_ReadsThePackWhenTheLastVariantIsRead()
	{
		// Arrange & Act
		(ServiceProvider provider, List<FeatureFinding> problems) = Register(EngineOf("alpha_os"), PackOf("beta-pack", ["beta_os"], "beta-format", "gamma-format", "alpha-format"));
		using ServiceProvider container = provider;

		// Assert
		Assert.Empty(problems);
	}

	/// <summary>
	/// Verifies that the engine's own content counts: a platform that the engine serves, compared ignoring case, is not reported for a pack the engine cannot read, and every other platform of the pack is, one problem for
	/// each, in the order the pack lists them.
	/// </summary>
	[Fact]
	public void AddTo_WithAnUnreadPack_ReportsEveryPlatformTheEngineDoesNotServeItself()
	{
		// Arrange & Act
		(ServiceProvider provider, List<FeatureFinding> problems) = Register(EngineOf("Alpha_OS"), PackOf("beta-pack", ["alpha_os", "beta_os", "gamma_os"], "beta-format"));
		using ServiceProvider container = provider;

		// Assert
		Assert.Equal(["beta-pack.alpha-format.beta_os", "beta-pack.alpha-format.gamma_os"], problems.Select(static problem => problem.Key));
		Assert.All(problems, static problem => Assert.Equal(FeatureSeverity.Problem, problem.Severity));
	}

	/// <summary>
	/// Verifies that every unread pack is reported, not only the first.
	/// </summary>
	[Fact]
	public void AddTo_WithSeveralUnreadPacks_ReportsEachOfThem()
	{
		// Arrange & Act
		(ServiceProvider provider, List<FeatureFinding> problems) = Register(EngineOf("alpha_os"), PackOf("beta-pack", ["beta_os"], "beta-format"), PackOf("alpha-pack", ["alpha_os"], "alpha-format"), PackOf("gamma-pack", ["gamma_os"], "gamma-format"));
		using ServiceProvider container = provider;

		// Assert
		Assert.Equal(["beta-pack.alpha-format.beta_os", "gamma-pack.alpha-format.gamma_os"], problems.Select(static problem => problem.Key));
	}

	/// <summary>
	/// Verifies that a key whose parts together are longer than a name can be is cut to 55 characters and ends in a hyphen and eight hex characters that fingerprint the whole text: a pack id of 64 characters, the longest a name can be, and two platforms
	/// give two different keys, as long as a name can be. The fingerprints are fixed literals (the first eight hex characters of the SHA-256 of <c>&lt;id&gt;.alpha-format.&lt;platform&gt;</c>).
	/// </summary>
	[Fact]
	public void AddTo_WithALongKey_CutsItAndEndsItInAFingerprintOfTheWholeText()
	{
		// Arrange
		string id = new('a', 64);

		// Act
		(ServiceProvider provider, List<FeatureFinding> problems) = Register(EngineOf("gamma_os"), PackOf(id, ["alpha_os", "beta_os"], "beta-format"));
		using ServiceProvider container = provider;

		// Assert
		Assert.Equal([new string('a', 55) + "-a1b4f10a", new string('a', 55) + "-e1b13fbe"], problems.Select(static problem => problem.Key));
	}

	/// <summary>
	/// Verifies that two packs whose ids share their first characters, and that list the same platform, keep two keys and two listed messages, because the fingerprint covers the whole text (the pack ids are 59 characters, so the first 55 of the two texts are the same).
	/// </summary>
	[Fact]
	public void AddTo_WithTwoPacksWhoseIdsShareTheirFirstCharacters_ReportsThemUnderTwoKeysAndTwoMessages()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		TestTemplatesBuilder builder = new(services, null, "alpha-format");

		// Act
		EngineOf("alpha_os").AddTo(builder, [PackOf(new string('a', 56) + "one", ["beta_os"], "beta-format"), PackOf(new string('a', 56) + "two", ["beta_os"], "beta-format")]);
		using ServiceProvider provider = services.BuildServiceProvider();
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		// Assert
		string[] keys = [.. provider.GetRequiredService<FeatureCatalog>().Findings.Where(static finding => finding.Seam == SEAM).Select(static finding => finding.Key)];
		Assert.Equal([new string('a', 55) + "-d3d562ab", new string('a', 55) + "-7a547fee"], keys);
		Assert.Equal(
			[
				"NetTiller feature problem on the seam 'template-pack' (key '" + new string('a', 55) + "-d3d562ab'): " + TEXT,
				"NetTiller feature problem on the seam 'template-pack' (key '" + new string('a', 55) + "-7a547fee'): " + TEXT,
			],
			failure.Failures);
	}

	/// <summary>
	/// Verifies that two engines whose formats share the characters that a plain cut would keep (<c>alpha-format</c> and <c>alpha-fortran</c>, under a pack id of 60 characters) are told apart by the fingerprint: the same pack and platform under the two engines
	/// give two different keys.
	/// </summary>
	[Fact]
	public void AddTo_WithTwoEnginesWhoseKeysShareTheirFirstCharacters_ReportsThemUnderTwoKeys()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		TemplatePack pack = PackOf(new string('a', 60), ["beta_os"], "gamma-format");

		// Act
		new TemplateEngineRegistration("alpha-format", ["alpha_os"], OWNER, static _ => new NamedParser("alpha")).AddTo(new TestTemplatesBuilder(services, null, "alpha-format"), [pack]);
		new TemplateEngineRegistration("alpha-fortran", ["alpha_os"], OWNER, static _ => new NamedParser("fortran")).AddTo(new TestTemplatesBuilder(services, null, "alpha-fortran"), [pack]);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(
			[new string('a', 55) + "-44cfe673", new string('a', 55) + "-bec50773"],
			provider.GetRequiredService<FeatureCatalog>().Findings.Where(static finding => finding.Seam == SEAM).Select(static finding => finding.Key));
	}

	/// <summary>
	/// Verifies where the key stops being the text itself: a text of 64 characters is the key as it is, one of 65 or more is cut to 55 characters and ends in a hyphen and its fingerprint (fixed literals of the SHA-256 of the text). The format of the engine in
	/// these rows is <c>alpha-format</c>, twelve characters, and the pack id and the platform are one repeated letter each.
	/// </summary>
	/// <param name="idLength">The length of the pack id.</param>
	/// <param name="platformLength">The length of the platform.</param>
	/// <param name="fingerprint">The eight hex characters that end the key, or an empty text when the key is the whole text.</param>
	[Theory]
	[InlineData(3, 40, "")]
	[InlineData(40, 10, "")]
	[InlineData(40, 11, "2c6de682")]
	[InlineData(1, 64, "6cba0c5d")]
	[InlineData(64, 64, "b0f3da7f")]
	public void AddTo_WithAKeyOfAboutTheLongestLength_KeepsItWholeUpTo64CharactersAndFingerprintsTheRest(int idLength, int platformLength, string fingerprint)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(fingerprint);
		string platform = new('b', platformLength);
		string text = new string('a', idLength) + ".alpha-format." + platform;

		// Act
		(ServiceProvider provider, List<FeatureFinding> problems) = Register(EngineOf("alpha_os"), PackOf(new string('a', idLength), [platform], "beta-format"));
		using ServiceProvider container = provider;

		// Assert
		Assert.Equal(fingerprint.Length == 0 ? text : text[..55] + "-" + fingerprint, Assert.Single(problems).Key);
	}

	/// <summary>
	/// Verifies, for a builder of the default domain and for one with a name, that a pack that is invalid in any one member, placed after a pack that would have been reported, makes the call throw the exception of that member (exact type and
	/// parameter name, no value in the message) and leaves nothing behind: no problem is recorded, no registration is added for either domain, and the service collection has the same number of registrations as before.
	/// </summary>
	/// <param name="defect">The defect of the second pack.</param>
	/// <param name="expected">The exact type of the exception.</param>
	/// <param name="member">The name of the member the exception carries.</param>
	/// <param name="keyed">Whether the builder has a name.</param>
	[Theory]
	[InlineData("id-null", typeof(ArgumentNullException), "Id", false)]
	[InlineData("id-grammar", typeof(ArgumentException), "Id", false)]
	[InlineData("platform-grammar", typeof(ArgumentException), "platform", false)]
	[InlineData("platforms-null", typeof(ArgumentNullException), "Platforms", false)]
	[InlineData("variants-null", typeof(ArgumentNullException), "Variants", false)]
	[InlineData("platform-element-null", typeof(ArgumentNullException), "platform", false)]
	[InlineData("variant-element-null", typeof(ArgumentNullException), "variant", false)]
	[InlineData("pack-null", typeof(ArgumentNullException), "pack", false)]
	[InlineData("format-null", typeof(ArgumentNullException), "Format", false)]
	[InlineData("source-null", typeof(ArgumentNullException), "Source", false)]
	[InlineData("id-null", typeof(ArgumentNullException), "Id", true)]
	[InlineData("id-grammar", typeof(ArgumentException), "Id", true)]
	[InlineData("platform-grammar", typeof(ArgumentException), "platform", true)]
	[InlineData("platforms-null", typeof(ArgumentNullException), "Platforms", true)]
	[InlineData("variants-null", typeof(ArgumentNullException), "Variants", true)]
	[InlineData("platform-element-null", typeof(ArgumentNullException), "platform", true)]
	[InlineData("variant-element-null", typeof(ArgumentNullException), "variant", true)]
	[InlineData("pack-null", typeof(ArgumentNullException), "pack", true)]
	[InlineData("format-null", typeof(ArgumentNullException), "Format", true)]
	[InlineData("source-null", typeof(ArgumentNullException), "Source", true)]
	public void AddTo_WithAnInvalidPackAfterAnUnreadableOne_ThrowsTheNamedException_AndRecordsAndRegistersNothing(string defect, Type expected, string member, bool keyed)
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		int before = services.Count;
		TestTemplatesBuilder builder = new(services, keyed ? "lab" : null, "alpha-format");
		TemplateVariant read = new("alpha-format", 1, new TestTemplateSource("a.template"));
		TemplatePack unreadable = PackOf("beta-pack", ["beta_os"], "beta-format");
		TemplatePack invalid = defect switch
		{
			"pack-null" => null!,
			"id-null" => new TemplatePack(null!, ["alpha_os"], [read]),
			"id-grammar" => new TemplatePack("not a name", ["alpha_os"], [read]),
			"platform-grammar" => new TemplatePack("alpha-pack", ["not a name"], [read]),
			"platforms-null" => new TemplatePack("alpha-pack", null!, [read]),
			"variants-null" => new TemplatePack("alpha-pack", ["alpha_os"], null!),
			"platform-element-null" => new TemplatePack("alpha-pack", [null!], [read]),
			"variant-element-null" => new TemplatePack("alpha-pack", ["alpha_os"], [null!]),
			"format-null" => new TemplatePack("alpha-pack", ["alpha_os"], [new TemplateVariant(null!, 1, new TestTemplateSource())]),
			_ => new TemplatePack("alpha-pack", ["alpha_os"], [new TemplateVariant("alpha-format", 1, null!)]),
		};

		// Act
		Exception failure = Assert.Throws(expected, () => EngineOf("alpha_os").AddTo(builder, [unreadable, invalid]));
		int after = services.Count;
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(member, Assert.IsAssignableFrom<ArgumentException>(failure).ParamName);
		Assert.DoesNotContain("not a name", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(provider.GetRequiredService<FeatureCatalog>().Findings, static finding => finding.Seam == SEAM);
		Assert.Empty(provider.GetServices<TemplateEngineRegistration>());
		Assert.Empty(provider.GetKeyedServices<TemplateEngineRegistration>("lab"));
		Assert.Equal(before, after);
	}

	/// <summary>
	/// Verifies that every sequence and list of the packs is read once, while it is checked, and that the copies that were checked are the only thing used afterwards: the packs, the platforms and the variants of a pack that
	/// is reported are each enumerated exactly once.
	/// </summary>
	[Fact]
	public void AddTo_ReadsThePacksAndTheirListsOnce()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		EnumerationCountingList<string> platforms = new(["beta_os"]);
		EnumerationCountingList<TemplateVariant> variants = new([new TemplateVariant("beta-format", 1, new TestTemplateSource())]);
		EnumerationCountingList<TemplatePack> packs = new([new TemplatePack("beta-pack", platforms, variants)]);

		// Act
		EngineOf("alpha_os").AddTo(new TestTemplatesBuilder(services, null, "alpha-format"), packs);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal([1, 1, 1], [packs.Enumerations, platforms.Enumerations, variants.Enumerations]);
		Assert.Equal(["beta-pack.alpha-format.beta_os"], provider.GetRequiredService<FeatureCatalog>().Findings.Where(static finding => finding.Seam == SEAM).Select(static finding => finding.Key));
	}

	/// <summary>
	/// Verifies that what is checked is what is used: the platforms and the variants of a pack are lists that hold other items at every enumeration after the first (a platform outside the grammar, a variant that
	/// the engine reads), and the call neither throws nor changes its verdict, because the later contents are never read.
	/// </summary>
	[Fact]
	public void AddTo_UsesWhatItCheckedAndNotWhatTheListsHoldLater()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		TemplateVariant unread = new("beta-format", 1, new TestTemplateSource());
		TemplateVariant read = new("alpha-format", 1, new TestTemplateSource());
		ChangingList<string> platforms = new(["beta_os"], ["not a name"]);
		ChangingList<TemplateVariant> variants = new([unread], [read]);

		// Act
		EngineOf("alpha_os").AddTo(new TestTemplatesBuilder(services, null, "alpha-format"), [new TemplatePack("beta-pack", platforms, variants)]);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["beta-pack.alpha-format.beta_os"], provider.GetRequiredService<FeatureCatalog>().Findings.Where(static finding => finding.Seam == SEAM).Select(static finding => finding.Key));
		_ = Assert.Single(provider.GetServices<TemplateEngineRegistration>());
	}

	/// <summary>
	/// Verifies that a pack is read through any format of the builder, not only the format of the registration: with a builder that reads two formats, a pack of the second one is read, and a pack of a third one is a problem.
	/// </summary>
	[Fact]
	public void AddTo_ReadsAPackThroughAnyFormatOfTheBuilder_AndNotOnlyTheFormatOfTheRegistration()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		TestTemplatesBuilder builder = new(services, null, "alpha-format", "gamma-format");

		// Act
		EngineOf("alpha_os").AddTo(builder, [PackOf("gamma-pack", ["gamma_os"], "gamma-format"), PackOf("delta-pack", ["delta_os"], "delta-format")]);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["delta-pack.alpha-format.delta_os"], provider.GetRequiredService<FeatureCatalog>().Findings.Where(static finding => finding.Seam == SEAM).Select(static finding => finding.Key));
	}

	/// <summary>
	/// Verifies that a builder with a name reports an unread pack too, as a problem of that credential domain.
	/// </summary>
	[Fact]
	public void AddTo_ForAKeyedBuilder_ReportsAnUnreadPackForThatDomain()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		TestTemplatesBuilder builder = new(services, "lab", "alpha-format");

		// Act
		EngineOf("alpha_os").AddTo(builder, [PackOf("beta-pack", ["beta_os"], "beta-format")]);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(
			new FeatureFinding("template-pack", "beta-pack.alpha-format.beta_os", "lab", FeatureSeverity.Problem, TEXT, "GoldBull.NetTiller.Core"),
			Assert.Single(provider.GetRequiredService<FeatureCatalog>().Findings, static finding => finding.Seam == SEAM));
	}

	/// <summary>
	/// Verifies that a pack id or a platform outside the grammar of names is refused with fixed text that does not repeat it, when it would have to be written into a problem.
	/// </summary>
	/// <param name="id">The id of the pack.</param>
	/// <param name="platform">The platform of the pack.</param>
	/// <param name="parameter">The parameter that is refused.</param>
	[Theory]
	[InlineData("not a name", "beta_os", "Id")]
	[InlineData("beta-pack", "not a name", "platform")]
	public void AddTo_WithANameOutsideTheGrammar_IsRefusedWithoutRepeatingIt(string id, string platform, string parameter)
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		TestTemplatesBuilder builder = new(services, null, "alpha-format");

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => EngineOf("alpha_os").AddTo(builder, [PackOf(id, [platform], "beta-format")]));

		// Assert
		Assert.Equal(parameter, failure.ParamName);
		Assert.DoesNotContain("not a name", failure.Message, StringComparison.Ordinal);
	}
}
