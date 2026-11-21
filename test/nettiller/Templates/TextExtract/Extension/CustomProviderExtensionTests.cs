// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Providers;

using static GoldBull.NetTiller.Templates.TextExtract.Extension.ConsumerCollections;
using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;

namespace GoldBull.NetTiller.Templates.TextExtract.Extension;

/// <summary>
/// Tests of a consumer that adds templates with its own providers: a <see cref="LibraryTemplateProvider"/> over an in-memory catalog and a hand-written <see cref="ITextExtractTemplateProvider"/>, consulted after the directory and before the bundled templates.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CustomProviderExtensionTests : IDisposable
{
	private readonly TemporaryTemplateDirectory _directory = new();

	/// <summary>Deletes the temporary directory.</summary>
	public void Dispose() => _directory.Dispose();

	/// <summary>A provider over an in-memory catalog and template source adds a command that the bundle lacks.</summary>
	[Fact]
	public void TryParse_LibraryProviderWithANewCommand_ParsesIt()
	{
		// Arrange
		LibraryTemplateProvider widgets = Provider(WIDGET_CATALOG, new Dictionary<string, string> { [WIDGET_TEMPLATE_NAME] = WIDGET_TEMPLATE });
		using ServiceProvider host = Host(options => options.Providers.Add(widgets));
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse(WIDGET_PLATFORM, WIDGET_COMMAND, Lf(WIDGET_OUTPUT), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(["alpha", "beta"], outcome.Records.Select(static record => record.Values["name"]));
	}

	/// <summary>A provider whose entry covers a bundled command takes it over, because the providers are consulted before the bundle.</summary>
	[Fact]
	public void TryParse_LibraryProviderForABundledCommand_WinsOverTheBundle()
	{
		// Arrange
		using ServiceProvider host = Host(static options => options.Providers.Add(ModuleProvider()));
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse(CISCO_PLATFORM, CISCO_MODULE_COMMAND, ModuleOutput(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(["1", "2"], outcome.Records.Select(static record => record.Values["slot"]));
	}

	/// <summary>The bundled entries that the provider does not cover still work.</summary>
	[Fact]
	public void TryParse_LibraryProvider_LeavesTheOtherBundledEntriesWorking()
	{
		// Arrange
		using ServiceProvider host = Host(static options => options.Providers.Add(ModuleProvider()));
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse(CISCO_PLATFORM, CISCO_POWER_COMMAND, PowerOutput(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(["PS1", "PS2"], outcome.Records.Select(static record => record.Values["ps"]));
	}

	/// <summary>A template of a provider is found by its name, also when no catalog entry uses it.</summary>
	[Fact]
	public void TryParse_NameOfATemplateOfTheProvider_UsesThatTemplate()
	{
		// Arrange
		LibraryTemplateProvider widgets = Provider(EMPTY_CATALOG, new Dictionary<string, string> { [WIDGET_TEMPLATE_NAME] = WIDGET_TEMPLATE });
		using ServiceProvider host = Host(options => options.Providers.Add(widgets));
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse("any_platform", "any command", Lf(WIDGET_OUTPUT), templateName: WIDGET_TEMPLATE_NAME, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(2, outcome.Records.Count);
	}

	/// <summary>The directory is consulted before a provider: for a command that both cover, the directory template is used and the provider is not asked.</summary>
	[Fact]
	public void TryParse_DirectoryAndProviderCoverTheCommand_UseTheDirectory()
	{
		// Arrange
		string path = _directory.WriteCollection(Catalog((CISCO_PLATFORM, CISCO_MODULE_COMMAND, "from_directory")), new Dictionary<string, string> { ["from_directory"] = Identified("FROM_DIRECTORY") });
		RecordingTemplateProvider provider = new("provider", ModuleProvider());
		using ServiceProvider host = Host(options =>
		{
			options.TemplateDirectory = path;
			options.Providers.Add(provider);
		});
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse(CISCO_PLATFORM, CISCO_MODULE_COMMAND, "first\nsecond\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(["first", "second"], outcome.Records.Select(static record => record.Values["from_directory"]));
		Assert.Equal(0, provider.FindCount);
	}

	/// <summary>A hand-written provider is consulted after the directory and before the bundle: asked for a pair that the directory lacks, answering null, it lets the bundle parse.</summary>
	[Fact]
	public void TryParse_HandWrittenProviderWithoutAnEntry_IsAskedAndLetsTheBundleAnswer()
	{
		// Arrange
		string path = _directory.WriteCollection(WIDGET_CATALOG, new Dictionary<string, string> { [WIDGET_TEMPLATE_NAME] = WIDGET_TEMPLATE });
		ConcurrentQueue<string> log = new();
		RecordingTemplateProvider custom = new("custom", new EmptyTemplateProvider(), log);
		using ServiceProvider host = Host(options =>
		{
			options.TemplateDirectory = path;
			options.Providers.Add(custom);
		});
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse(CISCO_PLATFORM, CISCO_POWER_COMMAND, PowerOutput(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal([(CISCO_PLATFORM, CISCO_POWER_COMMAND)], custom.Finds);
		Assert.Equal(["custom"], log);
	}

	/// <summary>A hand-written provider is not asked for a pair that the directory covers.</summary>
	[Fact]
	public void TryParse_PairOfTheDirectory_DoesNotAskTheHandWrittenProvider()
	{
		// Arrange
		string path = _directory.WriteCollection(WIDGET_CATALOG, new Dictionary<string, string> { [WIDGET_TEMPLATE_NAME] = WIDGET_TEMPLATE });
		RecordingTemplateProvider custom = new("custom", new EmptyTemplateProvider());
		using ServiceProvider host = Host(options =>
		{
			options.TemplateDirectory = path;
			options.Providers.Add(custom);
		});
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse(WIDGET_PLATFORM, WIDGET_COMMAND, Lf(WIDGET_OUTPUT), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(0, custom.FindCount);
	}

	/// <summary>The providers of the list are asked in the order they were added.</summary>
	[Fact]
	public void TryParse_TwoProviders_AreAskedInTheOrderOfTheList()
	{
		// Arrange
		ConcurrentQueue<string> log = new();
		RecordingTemplateProvider first = new("first", new EmptyTemplateProvider(), log);
		RecordingTemplateProvider second = new("second", Provider(WIDGET_CATALOG, new Dictionary<string, string> { [WIDGET_TEMPLATE_NAME] = WIDGET_TEMPLATE }), log);
		using ServiceProvider host = Host(options =>
		{
			options.Providers.Add(first);
			options.Providers.Add(second);
		});
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse(WIDGET_PLATFORM, WIDGET_COMMAND, Lf(WIDGET_OUTPUT), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(["first", "second"], log);
	}

	/// <summary>A template read by name is looked up in the same order, and the bundle is asked last.</summary>
	[Fact]
	public void TryParse_NameOfABundledTemplate_AsksTheProviderBeforeTheBundle()
	{
		// Arrange
		ConcurrentQueue<string> log = new();
		RecordingTemplateProvider custom = new("custom", new EmptyTemplateProvider(), log);
		using ServiceProvider host = Host(options => options.Providers.Add(custom));
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse("any_platform", "any command", PowerOutput(), templateName: CISCO_POWER_TEMPLATE, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal([CISCO_POWER_TEMPLATE], custom.Names);
	}

	/// <summary>A hand-written provider whose source is unusable is reported as a failed parse with the fixed sentence, and the bundle does not answer in its place.</summary>
	[Fact]
	public void TryParse_HandWrittenProviderThrowsInvalidOperationException_ReportsTheFixedSentenceAndNothingOfTheException()
	{
		// Arrange
		ThrowingTemplateProvider unusable = new(new InvalidOperationException("the secret detail of the source"));
		using ServiceProvider host = Host(options => options.Providers.Add(unusable));
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse(CISCO_PLATFORM, CISCO_MODULE_COMMAND, ModuleOutput(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.Empty(outcome.Records);
		Assert.Equal("The template source could not be used.", outcome.Error);
		Assert.Equal(1, unusable.Calls);
	}

	/// <summary>A hand-written provider that throws an I/O exception is reported as a failed parse, not thrown, and the message of the exception is not forwarded.</summary>
	[Fact]
	public void TryParse_HandWrittenProviderThrowsIOException_ReportsAFailedParse()
	{
		// Arrange
		ThrowingTemplateProvider unusable = new(new IOException("the secret path of the source"));
		using ServiceProvider host = Host(options => options.Providers.Add(unusable));
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse(CISCO_PLATFORM, CISCO_MODULE_COMMAND, ModuleOutput(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.Empty(outcome.Records);
		Assert.DoesNotContain("secret", outcome.Error, StringComparison.Ordinal);
	}

	/// <summary>The same provider instance serves the consumer who resolves it: the registered provider answers like the parser does.</summary>
	[Fact]
	public void Find_ResolvedProvider_AnswersLikeTheParser()
	{
		// Arrange
		using ServiceProvider host = Host(static options => options.Providers.Add(ModuleProvider()));
		ITextExtractTemplateProvider provider = host.GetRequiredService<ITextExtractTemplateProvider>();

		// Act
		LibraryLookup? overridden = provider.Find(CISCO_PLATFORM, CISCO_MODULE_COMMAND);
		LibraryLookup? bundled = provider.Find(CISCO_PLATFORM, CISCO_VERSION_COMMAND);

		// Assert
		Assert.Equal(MODULE_TEMPLATE_NAME, overridden!.Set!.Name);
		Assert.Equal(CISCO_VERSION_TEMPLATE, bundled!.Set!.Name);
	}
}
