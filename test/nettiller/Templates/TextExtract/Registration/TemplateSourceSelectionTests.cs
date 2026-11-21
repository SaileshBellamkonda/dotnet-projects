// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Providers;

using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

/// <summary>
/// Tests of how <c>UseTextExtractTemplates</c> combines the template sources: one source is the provider itself, several sources are asked in the order directory, then the providers of the list, and no source at all is a provider that holds nothing, because the engine has no template of its own.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateSourceSelectionTests : IDisposable
{
	private const string LAB_PLATFORM = "lab_os";

	private readonly TemporaryTemplateDirectory _directory = new();

	/// <summary>Deletes the temporary directory.</summary>
	public void Dispose() => _directory.Dispose();

	private static ServiceProvider Build(Action<TextExtractTemplateOptions>? configure)
	{
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }, configure);
		return services.BuildServiceProvider();
	}

	private string WriteDirectory(params IReadOnlyList<string> commands)
	{
		List<(string Platform, string Command, string Template)> entries = [];
		Dictionary<string, string> templates = new(StringComparer.Ordinal);
		foreach (string command in commands)
		{
			string name = IdentifyingName("dir", command);
			entries.Add((LAB_PLATFORM, command, name));
			templates[name] = Identified("DIR");
		}

		return _directory.WriteCollection(Catalog([.. entries]), templates);
	}

	#region One source

	/// <summary>With no source at all the registration is valid and the registered provider holds nothing: a lookup finds no entry, also not for the commands of a vendor pack, and a template that is asked for by name is not found.</summary>
	[Fact]
	public void Provider_NoSource_HoldsNothing()
	{
		// Arrange & Act
		using ServiceProvider provider = Build(null);
		ITextExtractTemplateProvider resolved = provider.GetRequiredService<ITextExtractTemplateProvider>();

		// Assert
		Assert.Null(resolved.Find(ARISTA_PLATFORM, ARISTA_VERSION_COMMAND));
		Assert.Null(resolved.Find(LAB_PLATFORM, "show one"));
		TemplateParseResult byName = resolved.GetTemplate(ARISTA_VERSION_TEMPLATE);
		Assert.False(byName.Succeeded);
		Assert.Equal(DiagnosticCodes.TX2014, Assert.Single(byName.Diagnostics).Code);
	}

	/// <summary>With no source at all the parser of the container answers every command with a missing template and no exception.</summary>
	[Fact]
	public void Parser_NoSource_ReportsEveryCommandAsHavingNoTemplate()
	{
		// Arrange
		using ServiceProvider provider = Build(null);
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse(ARISTA_PLATFORM, ARISTA_HOSTNAME_COMMAND, ARISTA_HOSTNAME_OUTPUT, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Empty(outcome.Records);
	}

	/// <summary>A directory is the only source, and the registered provider is the directory provider itself.</summary>
	[Fact]
	public void Provider_Directory_IsTheDirectoryProvider()
	{
		// Arrange
		string path = WriteDirectory("show one");

		// Act
		using ServiceProvider provider = Build(options => options.TemplateDirectory = path);

		// Assert
		Assert.IsType<DirectoryTemplateProvider>(provider.GetRequiredService<ITextExtractTemplateProvider>());
	}

	/// <summary>One provider of the list is the only source, and the registered provider is that provider.</summary>
	[Fact]
	public void Provider_OneProvider_IsThatProvider()
	{
		// Arrange
		LibraryTemplateProvider mine = Identifying("mine", LAB_PLATFORM, "show one");

		// Act
		using ServiceProvider provider = Build(options => options.Providers.Add(mine));

		// Assert
		Assert.Same(mine, provider.GetRequiredService<ITextExtractTemplateProvider>());
	}

	/// <summary>The parser is built over the one provider, whichever source it is.</summary>
	[Fact]
	public void Parser_OneProvider_AsksThatProvider()
	{
		// Arrange
		RecordingTemplateProvider mine = new("mine", Identifying("mine", LAB_PLATFORM, "show one"));
		using ServiceProvider provider = Build(options => options.Providers.Add(mine));
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse(LAB_PLATFORM, "show one", "anything", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal([(LAB_PLATFORM, "show one")], mine.Finds);
	}

	#endregion

	#region Several sources

	/// <summary>Two providers of the list are a composite.</summary>
	[Fact]
	public void Provider_TwoProviders_IsAComposite()
	{
		// Arrange & Act
		using ServiceProvider provider = Build(static options =>
		{
			options.Providers.Add(Identifying("a", LAB_PLATFORM, "show one"));
			options.Providers.Add(Identifying("b", LAB_PLATFORM, "show one"));
		});

		// Assert
		Assert.IsType<CompositeTemplateProvider>(provider.GetRequiredService<ITextExtractTemplateProvider>());
	}

	/// <summary>A directory and a provider are a composite.</summary>
	[Fact]
	public void Provider_DirectoryAndAProvider_IsAComposite()
	{
		// Arrange
		string path = WriteDirectory("show one");

		// Act
		using ServiceProvider provider = Build(options =>
		{
			options.TemplateDirectory = path;
			options.Providers.Add(Identifying("a", LAB_PLATFORM, "show two"));
		});

		// Assert
		Assert.IsType<CompositeTemplateProvider>(provider.GetRequiredService<ITextExtractTemplateProvider>());
	}

	/// <summary>
	/// The directory is asked first, then the providers of the list in order: for each command the first source that has an entry gives the template set.
	/// </summary>
	/// <param name="platform">The platform to look up.</param>
	/// <param name="command">The command to look up.</param>
	/// <param name="expectedSet">The name of the template set that is expected.</param>
	/// <param name="expectedAsked">The labels of the recording providers that are expected to have been asked, in order.</param>
	[Theory]
	[InlineData(LAB_PLATFORM, "show one", "dir_show_one", "")]
	[InlineData(LAB_PLATFORM, "show two", "a_show_two", "A")]
	[InlineData(LAB_PLATFORM, "show three", "b_show_three", "A,B")]
	public void Find_DirectoryThenProviders_TheFirstEntryWins(string platform, string command, string expectedSet, string expectedAsked)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(expectedAsked);
		string path = WriteDirectory("show one");
		ConcurrentQueue<string> log = new();
		RecordingTemplateProvider a = new("A", Identifying("a", LAB_PLATFORM, "show one", "show two"), log);
		RecordingTemplateProvider b = new("B", Identifying("b", LAB_PLATFORM, "show one", "show two", "show three"), log);
		using ServiceProvider provider = Build(options =>
		{
			options.TemplateDirectory = path;
			options.Providers.Add(a);
			options.Providers.Add(b);
		});
		ITextExtractTemplateProvider resolved = provider.GetRequiredService<ITextExtractTemplateProvider>();

		// Act
		LibraryLookup? lookup = resolved.Find(platform, command);

		// Assert
		Assert.NotNull(lookup);
		Assert.Equal(expectedSet, lookup.Set!.Name);
		Assert.Equal(expectedAsked.Length == 0 ? [] : expectedAsked.Split(','), log);
	}

	/// <summary>Without a directory the providers of the list are asked in order.</summary>
	[Theory]
	[InlineData(LAB_PLATFORM, "show one", "a_show_one")]
	[InlineData(LAB_PLATFORM, "show two", "b_show_two")]
	public void Find_Providers_TheFirstEntryWins(string platform, string command, string expectedSet)
	{
		// Arrange
		using ServiceProvider provider = Build(static options =>
		{
			options.Providers.Add(Identifying("a", LAB_PLATFORM, "show one"));
			options.Providers.Add(Identifying("b", LAB_PLATFORM, "show one", "show two"));
		});
		ITextExtractTemplateProvider resolved = provider.GetRequiredService<ITextExtractTemplateProvider>();

		// Act
		LibraryLookup? lookup = resolved.Find(platform, command);

		// Assert
		Assert.NotNull(lookup);
		Assert.Equal(expectedSet, lookup.Set!.Name);
	}

	/// <summary>The engine holds no template of its own: a command that the providers of the list do not cover, one that a vendor pack covers included, is asked of the providers and is found by none; so is a template read by name.</summary>
	[Fact]
	public void Find_ProviderDoesNotCoverTheCommand_NothingElseAnswers()
	{
		// Arrange
		RecordingTemplateProvider mine = new("mine", Identifying("mine", LAB_PLATFORM, "show one"));
		using ServiceProvider provider = Build(options => options.Providers.Add(mine));
		ITextExtractTemplateProvider resolved = provider.GetRequiredService<ITextExtractTemplateProvider>();

		// Act
		LibraryLookup? lookup = resolved.Find(ARISTA_PLATFORM, ARISTA_VERSION_COMMAND);
		TemplateParseResult byName = resolved.GetTemplate(ARISTA_VERSION_TEMPLATE);

		// Assert
		Assert.Null(lookup);
		Assert.False(byName.Succeeded);
		Assert.Equal(1, mine.FindCount);
	}

	/// <summary>A template read by name is looked up in the same order: the directory first, then the providers.</summary>
	[Theory]
	[InlineData("dir_show_one", "DIR")]
	[InlineData("a_show_two", "A")]
	public void GetTemplate_DirectoryThenProviders_TheFirstProviderThatKnowsTheNameWins(string name, string expectedField)
	{
		// Arrange
		string path = WriteDirectory("show one");
		using ServiceProvider provider = Build(options =>
		{
			options.TemplateDirectory = path;
			options.Providers.Add(Identifying("a", LAB_PLATFORM, "show two"));
		});
		ITextExtractTemplateProvider resolved = provider.GetRequiredService<ITextExtractTemplateProvider>();

		// Act
		TemplateParseResult result = resolved.GetTemplate(name);

		// Assert
		Assert.True(result.Succeeded);
		Assert.Contains(expectedField, result.Template!.FieldNames);
	}

	#endregion

	#region Directory and providers without a pack

	/// <summary>With a directory and no pack, a command of a vendor pack that was not added is not found: the directory is the only source.</summary>
	[Fact]
	public void Find_Directory_DoesNotKnowTheCommandsOfAPackThatWasNotAdded()
	{
		// Arrange
		string path = WriteDirectory("show one");
		using ServiceProvider provider = Build(options => options.TemplateDirectory = path);
		ITextExtractTemplateProvider resolved = provider.GetRequiredService<ITextExtractTemplateProvider>();

		// Act
		LibraryLookup? ofAPack = resolved.Find(ARISTA_PLATFORM, ARISTA_VERSION_COMMAND);
		LibraryLookup? own = resolved.Find(LAB_PLATFORM, "show one");

		// Assert
		Assert.Null(ofAPack);
		Assert.NotNull(own);
		Assert.Equal("dir_show_one", own.Set!.Name);
	}

	/// <summary>With a directory and no pack, the parser reports a command of a vendor pack that was not added as having no template and parses the commands of the directory.</summary>
	[Fact]
	public void Parser_Directory_ParsesOnlyTheCommandsOfTheDirectory()
	{
		// Arrange
		string path = WriteDirectory("show one");
		using ServiceProvider provider = Build(options => options.TemplateDirectory = path);
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome ofAPack = parser.TryParse(ARISTA_PLATFORM, ARISTA_HOSTNAME_COMMAND, ARISTA_HOSTNAME_OUTPUT, cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome own = parser.TryParse(LAB_PLATFORM, "show one", "first\nsecond\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, ofAPack.Status);
		Assert.Equal(ParseStatus.Parsed, own.Status);
		Assert.Equal(["first", "second"], own.Records.Select(static record => record.Values["dir"]));
	}

	/// <summary>A directory and the providers of the list are asked in that order, and a command of a vendor pack that was not added is found by neither.</summary>
	[Fact]
	public void Find_DirectoryAndProviders_AskDirectoryThenProviders()
	{
		// Arrange
		string path = WriteDirectory("show one");
		ConcurrentQueue<string> log = new();
		RecordingTemplateProvider a = new("A", Identifying("a", LAB_PLATFORM, "show one", "show two"), log);
		using ServiceProvider provider = Build(options =>
		{
			options.TemplateDirectory = path;
			options.Providers.Add(a);
		});
		ITextExtractTemplateProvider resolved = provider.GetRequiredService<ITextExtractTemplateProvider>();

		// Act
		LibraryLookup? first = resolved.Find(LAB_PLATFORM, "show one");
		LibraryLookup? second = resolved.Find(LAB_PLATFORM, "show two");
		LibraryLookup? ofAPack = resolved.Find(ARISTA_PLATFORM, ARISTA_VERSION_COMMAND);

		// Assert
		Assert.Equal("dir_show_one", first!.Set!.Name);
		Assert.Equal("a_show_two", second!.Set!.Name);
		Assert.Null(ofAPack);
		Assert.Equal(2, a.FindCount);
	}

	#endregion
}
