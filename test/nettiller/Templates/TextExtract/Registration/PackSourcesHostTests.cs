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
/// Tests, through a real host, of the template packs that a host adds through <c>UseTextExtractTemplates</c>: the packs are template sources, asked after the template directory, the providers of the options and the added providers,
/// in the order they were added; a pack serves the platforms that it declares and no other; a pack that is not asked about is not read; and a host whose only source is a readable pack starts.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PackSourcesHostTests : IDisposable
{
	private const string OWNER = "Contoso.Templates";

	private readonly TemporaryTemplateDirectory _directory = new();

	/// <summary>Deletes the temporary directory.</summary>
	public void Dispose() => _directory.Dispose();

	// A pack that answers each of the commands for one platform with a template that reads a record with one field named as the label.
	private static TemplatePack Labelled(string id, string label, string platform, params IReadOnlyList<string> commands) =>
		Pack(
			id,
			Source(Catalog([.. commands.Select(command => (platform, command, label + "_t"))]), new Dictionary<string, string> { [label + "_t"] = Identified(label) }),
			platform);

	private static ParseOutcome ParseOn(ServiceProvider provider, string platform, string command) => provider.GetRequiredService<ICliOutputParser>().TryParse(platform, command, "x\n");

	/// <summary>
	/// The sources of a host are asked in this order: the template directory, the providers of the options, the providers that were added with <c>AddTemplateProvider</c>, then the packs in the order they were added.
	/// Every source of a row answers the same platform and command with a record that carries its own label, so the label of the answer says which source answered; the sources that a row leaves out let the next one answer.
	/// </summary>
	/// <param name="withDirectory">Whether the host has a template directory.</param>
	/// <param name="withProviders">Whether the host has a provider in the options.</param>
	/// <param name="withAdded">Whether the host adds a provider with <c>AddTemplateProvider</c>.</param>
	/// <param name="packCount">The number of packs: the first answers with <c>packone</c>, the second with <c>packtwo</c>.</param>
	/// <param name="expectedLabel">The label of the source that answers.</param>
	[Theory]
	[InlineData(true, true, true, 2, "dir")]
	[InlineData(false, true, true, 2, "opt")]
	[InlineData(false, false, true, 2, "added")]
	[InlineData(false, false, false, 2, "packone")]
	[InlineData(false, false, false, 1, "packone")]
	public void UseTextExtractTemplates_AllSources_AreAskedInTheOrderDirectoryProvidersAddedPacks(bool withDirectory, bool withProviders, bool withAdded, int packCount, string expectedLabel)
	{
		// Arrange
		TemplatePack[] all = [Labelled("pack-one", "packone", PackSamples.SHARED_PLATFORM, PackSamples.SHARED_COMMAND), Labelled("pack-two", "packtwo", PackSamples.SHARED_PLATFORM, PackSamples.SHARED_COMMAND)];
		TemplatePack[] packs = [.. all.Take(packCount)];
		string? directory = withDirectory ? _directory.WriteCollection(Catalog((PackSamples.SHARED_PLATFORM, PackSamples.SHARED_COMMAND, "dir_t")), new Dictionary<string, string> { ["dir_t"] = Identified("dir") }) : null;
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		if (withAdded)
		{
			_ = builder.AddTemplateProvider(Identifying("added", PackSamples.SHARED_PLATFORM, PackSamples.SHARED_COMMAND));
		}

		_ = builder.UseTextExtractTemplates(
			templates =>
			{
				foreach (TemplatePack pack in packs)
				{
					_ = templates.AddPack(OWNER, pack);
				}
			},
			options =>
			{
				options.TemplateDirectory = directory;
				if (withProviders)
				{
					options.Providers.Add(Identifying("opt", PackSamples.SHARED_PLATFORM, PackSamples.SHARED_COMMAND));
				}
			});
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ParseOutcome outcome = ParseOn(provider, PackSamples.SHARED_PLATFORM, PackSamples.SHARED_COMMAND);

		// Assert
		Assert.Equal(expectedLabel, LabelOf(outcome));
	}

	/// <summary>A pack that declares the platform of a later pack answers the commands of its catalog, and a command that it does not cover is parsed by the later pack: the packs are asked in the order they were added.</summary>
	[Fact]
	public void UseTextExtractTemplates_PackOfAPlatformOfALaterPack_LeavesTheOtherCommandsToTheLaterPack()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static templates => templates.AddPack(OWNER, Labelled("pack-one", "packone", ARISTA_PLATFORM, "show clock")).AddAristaTemplates());
		using ServiceProvider provider = services.BuildServiceProvider();
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome byPack = parser.TryParse(ARISTA_PLATFORM, "show clock", "x\n", cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome byLaterPack = parser.TryParse(ARISTA_PLATFORM, ARISTA_HOSTNAME_COMMAND, ARISTA_HOSTNAME_OUTPUT, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("packone", LabelOf(byPack));
		Assert.Equal(ParseStatus.Parsed, byLaterPack.Status);
		Assert.NotEmpty(byLaterPack.Records);
	}

	/// <summary>
	/// A pack serves the platforms that it declares and no other, and a pack that nobody asks about is not read: the catalog of each pack matches every platform, yet the platform of the second pack is answered by the second pack only, the
	/// platform of a vendor that neither declares by neither, and the source of the first pack is opened once, on the first command for its platform, and not again.
	/// </summary>
	[Fact]
	public void UseTextExtractTemplates_TwoPacks_ReadsOnlyThePackThatDeclaresThePlatformAndOnlyOnce()
	{
		// Arrange
		CountingTemplateSource first = Source(Catalog((".*", FIRST_COMMAND, "first_t")), new Dictionary<string, string> { ["first_t"] = Identified("first") });
		CountingTemplateSource second = Source(Catalog((".*", FIRST_COMMAND, "second_t")), new Dictionary<string, string> { ["second_t"] = Identified("second") });
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureDrivers(static drivers => ListingDrivers.Add(drivers, "acme_os", "beta_os")).UseTextExtractTemplates(templates => templates.AddPack(OWNER, Pack("pack-one", first, "acme_os")).AddPack(OWNER, Pack("pack-two", second, "beta_os")));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ParseOutcome beta = ParseOn(provider, "beta_os", FIRST_COMMAND);
		_ = ParseOn(provider, ARISTA_PLATFORM, ARISTA_VERSION_COMMAND);
		int opensOfFirstBeforeItsPlatformWasAsked = first.Opened.Count;
		int nameReadsOfFirstBeforeItsPlatformWasAsked = first.NameReads;
		ParseOutcome acme = ParseOn(provider, "acme_os", FIRST_COMMAND);
		ParseOutcome betaAgain = ParseOn(provider, "beta_os", FIRST_COMMAND);

		// Assert
		Assert.Equal("second", LabelOf(beta));
		Assert.Equal("first", LabelOf(acme));
		Assert.Equal("second", LabelOf(betaAgain));
		Assert.Equal(0, opensOfFirstBeforeItsPlatformWasAsked);
		Assert.Equal(0, nameReadsOfFirstBeforeItsPlatformWasAsked);
		Assert.Equal(["index.textextract-catalog", "first_t.textextract"], first.Opened);
		Assert.Equal(["index.textextract-catalog", "second_t.textextract"], second.Opened);
	}

	/// <summary>A pack that a host adds is a template source: a platform and a command that only the pack covers are parsed from the pack.</summary>
	[Fact]
	public void UseTextExtractTemplates_PackOfTheHost_ParsesTheCommandsOfItsCatalog()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureDrivers(static drivers => ListingDrivers.Add(drivers, PLATFORM)).UseTextExtractTemplates(static templates => templates.AddPack(OWNER, Labelled("pack-one", "p", PLATFORM, FIRST_COMMAND)));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ParseOutcome outcome = Parse(provider.GetRequiredService<ICliOutputParser>(), FIRST_COMMAND);

		// Assert
		Assert.Equal("p", LabelOf(outcome));
	}

	/// <summary>A host whose only template source is a readable pack starts, and the pack answers.</summary>
	[Fact]
	public void UseTextExtractTemplates_ReadablePackAndNoOtherSource_Starts()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureDrivers(static drivers => ListingDrivers.Add(drivers, PLATFORM)).UseTextExtractTemplates(
			static templates => templates.AddPack(OWNER, Labelled("pack-one", "p", PLATFORM, FIRST_COMMAND)));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ParseOutcome outcome = Parse(provider.GetRequiredService<ICliOutputParser>(), FIRST_COMMAND);

		// Assert
		Assert.Equal("p", LabelOf(outcome));
	}

	/// <summary>A pack that TextExtract cannot read is no template source: a host whose only pack is of another format starts, and the provider of the engine holds nothing for the platform of the pack.</summary>
	[Fact]
	public void UseTextExtractTemplates_PackOfAnotherFormatAndNoOtherSource_IsNoSource()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static templates => templates.AddPack(OWNER, EnginePacks.In("other-format", "foreign-pack", PLATFORM)));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ITextExtractTemplateProvider resolved = provider.GetRequiredService<ITextExtractTemplateProvider>();

		// Assert
		Assert.Null(resolved.Find(PLATFORM, FIRST_COMMAND));
		Assert.True(HoldsNothing(resolved));
	}

	/// <summary>A pack that declares a platform but whose source holds no catalog fails the parse of that platform, as a directory without a catalog does, with an error that names the pack; the later pack that could parse the command is not asked instead.</summary>
	[Fact]
	public void UseTextExtractTemplates_PackOfAPlatformWithoutACatalog_FailsTheParseOfThatPlatform()
	{
		// Arrange
		CountingTemplateSource source = new(new Dictionary<string, string>());
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(templates => templates.AddPack(OWNER, Pack("pack-one", source, ARISTA_PLATFORM)).AddAristaTemplates());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ParseOutcome outcome = provider.GetRequiredService<ICliOutputParser>().TryParse(ARISTA_PLATFORM, ARISTA_HOSTNAME_COMMAND, ARISTA_HOSTNAME_OUTPUT, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.Equal("The template catalog of the template pack pack-one is missing.", outcome.Error);
	}

	// A host with one pack that declares the given platform and whose source holds nothing, so that the pack has no catalog; the structured chain of NetTiller reaches the parser through the adapter, which asks the platform of the device type
	// and then its fallback platforms. A host that has a fallback platform to answer adds the pack of the Cisco package, which serves the IOS platform that the device type falls back to.
	private static ServiceProvider HostWithAnEmptyPackFor(string platform, bool withTheCiscoPack = false)
	{
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(
			templates =>
			{
				_ = templates.AddPack(OWNER, Pack("pack-one", new CountingTemplateSource(new Dictionary<string, string>()), platform));
				if (withTheCiscoPack)
				{
					_ = templates.AddCiscoIosTemplates();
				}
			});
		return services.BuildServiceProvider();
	}

	private static StructuredParseOutcome ThroughTheChain(ServiceProvider provider, string platform, string command, string output) =>
		provider.GetRequiredService<StructuredOutputParserChain>().TryParse(platform, command, output, cancellationToken: TestContext.Current.CancellationToken);

	/// <summary>
	/// Through the adapter, a platform without fallback platforms that a pack declares without a catalog is reported as a failed parse: the adapter reports the last attempt, and the only attempt failed. The failure of the pack is not named
	/// at this level; the adapter drops the text of the error.
	/// </summary>
	[Fact]
	public void TheChain_PackWithoutACatalogForAPlatformWithoutFallbacks_ReportsAFailedParse()
	{
		// Arrange
		using ServiceProvider provider = HostWithAnEmptyPackFor(ARISTA_PLATFORM);

		// Act
		StructuredParseOutcome outcome = ThroughTheChain(provider, ARISTA_PLATFORM, ARISTA_HOSTNAME_COMMAND, ARISTA_HOSTNAME_OUTPUT);

		// Assert
		Assert.Equal(StructuredParseStatus.Failed, outcome.Status);
		Assert.Equal("A structured output parser could not process the output.", outcome.Message);
	}

	/// <summary>
	/// Through the adapter, the failure of a pack for the first platform of a device type is passed over when a fallback platform answers: the pack of the Cisco package parses the command for the fallback platform and the host sees a parsed document.
	/// </summary>
	[Fact]
	public void TheChain_PackWithoutACatalogForTheOwnPlatform_IsPassedOverWhenAFallbackPlatformAnswers()
	{
		// Arrange
		using ServiceProvider provider = HostWithAnEmptyPackFor("cisco_ioswlc", withTheCiscoPack: true);

		// Act
		StructuredParseOutcome outcome = ThroughTheChain(provider, "cisco_ioswlc", BundleSamples.VERSION_COMMAND, BundleSamples.SHOW_VERSION);

		// Assert
		Assert.Equal(StructuredParseStatus.Parsed, outcome.Status);
	}

	/// <summary>
	/// Through the adapter, the failure of a pack for the first platform of a device type is lost when no fallback platform answers: the adapter reports the last attempt, which found no template, so the host sees "not found" and not the failed
	/// pack. This is how the adapter behaves today; an unreadable pack that is a problem at start-up is a separate rule.
	/// </summary>
	[Fact]
	public void TheChain_PackWithoutACatalogForTheOwnPlatform_ReportsTheLastAttemptWhenNoFallbackPlatformAnswers()
	{
		// Arrange
		using ServiceProvider provider = HostWithAnEmptyPackFor("cisco_ioswlc");

		// Act
		StructuredParseOutcome outcome = ThroughTheChain(provider, "cisco_ioswlc", "show wlan summary", "Number of WLANs.................................. 1");

		// Assert
		Assert.Equal(StructuredParseStatus.NotFound, outcome.Status);
		Assert.Equal("No structured output parser covers the platform and command.", outcome.Message);
	}
}
