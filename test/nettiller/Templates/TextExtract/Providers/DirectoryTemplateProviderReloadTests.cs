// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;

namespace GoldBull.NetTiller.Templates.TextExtract.Providers;

/// <summary>
/// Tests of <see cref="DirectoryTemplateProvider.Reload"/>: it reads and validates the directory again and puts what it read in place of what was held, or throws and changes nothing, and a lookup sees one of the two, never a mix.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DirectoryTemplateProviderReloadTests : IDisposable
{
	private const string CATALOG_FILE = "index.textextract-catalog";
	private const string WIDGET_FILE = WIDGET_TEMPLATE_NAME + ".textextract";
	private const string PAIR_PLATFORM = "lab_os";
	private const string PAIR_COMMAND = "show pair";
	private const string TEMPLATE_ERRORS = "The templates of the template directory have errors: ";

	private static readonly Dictionary<string, string> _widgets = new() { [WIDGET_TEMPLATE_NAME] = WIDGET_TEMPLATE };
	private static readonly string[] _widgetFields = ["NAME", "SIZE", "TAGS"];

	// Two entries, each with a template of its own, so that a test can read one and leave the other unread.
	private static readonly string _twoEntries = Catalog((WIDGET_PLATFORM, WIDGET_COMMAND, WIDGET_TEMPLATE_NAME), (WIDGET_PLATFORM, "show more", "more_template"));

	private static readonly Dictionary<string, string> _twoTemplates = new() { [WIDGET_TEMPLATE_NAME] = WIDGET_TEMPLATE, ["more_template"] = Identified("MORE") };

	private readonly TemporaryTemplateDirectory _directory = new();

	/// <summary>Deletes the temporary directory.</summary>
	public void Dispose() => _directory.Dispose();

	private static IReadOnlyList<string> FieldsOf(DirectoryTemplateProvider provider, string platform = WIDGET_PLATFORM, string command = WIDGET_COMMAND)
	{
		LibraryLookup? lookup = provider.Find(platform, command);
		Assert.NotNull(lookup);
		Assert.True(lookup.Succeeded);
		return lookup.Set!.FieldNames;
	}

	private DirectoryTemplateProvider ProviderOf(string catalog, IReadOnlyDictionary<string, string> templates, string? subdirectory = null) =>
		new(_directory.WriteCollection(catalog, templates, subdirectory));

	private static TemplateCatalogException ReloadFailure(DirectoryTemplateProvider provider) => Assert.Throws<TemplateCatalogException>(provider.Reload);

	#region A reload that succeeds

	/// <summary>A template that was rewritten is served in its new form, by a lookup and by name.</summary>
	[Fact]
	public void Reload_TemplateRewritten_ServesTheNewTemplate()
	{
		// Arrange
		DirectoryTemplateProvider provider = ProviderOf(WIDGET_CATALOG, _widgets);
		Assert.Equal(_widgetFields, FieldsOf(provider));
		_ = _directory.WriteText(WIDGET_FILE, Identified("OTHER"));

		// Act
		provider.Reload();

		// Assert
		Assert.Equal(["OTHER"], FieldsOf(provider));
		Assert.Equal(["OTHER"], provider.GetTemplate(WIDGET_TEMPLATE_NAME).Template!.FieldNames);
	}

	/// <summary>An entry and a template file that were added are served.</summary>
	[Fact]
	public void Reload_EntryAndTemplateAdded_AreServed()
	{
		// Arrange
		DirectoryTemplateProvider provider = ProviderOf(WIDGET_CATALOG, _widgets);
		Assert.Null(provider.Find(WIDGET_PLATFORM, "show more"));
		_ = _directory.WriteCollection(_twoEntries, _twoTemplates);

		// Act
		provider.Reload();

		// Assert
		Assert.Equal(["MORE"], FieldsOf(provider, command: "show more"));
		Assert.True(provider.GetTemplate("more_template").Succeeded);
	}

	/// <summary>A template file that was removed together with its entry is no longer served, neither by a lookup nor by name.</summary>
	[Fact]
	public void Reload_TemplateRemovedWithItsEntry_IsNoLongerServed()
	{
		// Arrange
		DirectoryTemplateProvider provider = ProviderOf(_twoEntries, _twoTemplates);
		Assert.Equal(["MORE"], FieldsOf(provider, command: "show more"));
		_ = _directory.WriteText(CATALOG_FILE, WIDGET_CATALOG);
		File.Delete(Path.Combine(_directory.FullPath, "more_template.textextract"));

		// Act
		provider.Reload();

		// Assert
		Assert.Null(provider.Find(WIDGET_PLATFORM, "show more"));
		Assert.Equal(DiagnosticCodes.TX2014, Assert.Single(provider.GetTemplate("more_template").Diagnostics).Code);
		Assert.Equal(_widgetFields, FieldsOf(provider));
	}

	/// <summary>A file that no entry lists is read again when it is asked for by name after a reload.</summary>
	[Fact]
	public void Reload_FileThatNoEntryListsRewritten_IsReadAgain()
	{
		// Arrange
		DirectoryTemplateProvider provider = ProviderOf(EMPTY_CATALOG, _widgets);
		Assert.Equal(_widgetFields, provider.GetTemplate(WIDGET_TEMPLATE_NAME).Template!.FieldNames);
		_ = _directory.WriteText(WIDGET_FILE, Identified("OTHER"));

		// Act
		provider.Reload();

		// Assert
		Assert.Equal(["OTHER"], provider.GetTemplate(WIDGET_TEMPLATE_NAME).Template!.FieldNames);
	}

	/// <summary>A file with errors that no entry lists does not fail a reload: the catalog does not name it.</summary>
	[Fact]
	public void Reload_FileWithErrorsThatNoEntryLists_Succeeds()
	{
		// Arrange
		DirectoryTemplateProvider provider = ProviderOf(WIDGET_CATALOG, _widgets);
		_ = _directory.WriteText("spare.textextract", BROKEN_TEMPLATE);

		// Act
		provider.Reload();

		// Assert
		Assert.Equal(_widgetFields, FieldsOf(provider));
	}

	/// <summary>A reload before any lookup reads the templates then: removing the directory afterwards changes nothing.</summary>
	[Fact]
	public void Reload_BeforeAnyLookup_ReadsTheTemplatesAtOnce()
	{
		// Arrange
		DirectoryTemplateProvider provider = ProviderOf(WIDGET_CATALOG, _widgets, "templates");

		// Act
		provider.Reload();
		Directory.Delete(Path.Combine(_directory.FullPath, "templates"), recursive: true);

		// Assert
		Assert.Equal(_widgetFields, FieldsOf(provider));
		Assert.True(provider.GetTemplate(WIDGET_TEMPLATE_NAME).Succeeded);
	}

	#endregion

	#region A reload that fails

	/// <summary>A template with errors fails the reload with its file name, code and position, and the old library stays.</summary>
	[Fact]
	public void Reload_TemplateWithErrors_ThrowsNamingFileCodeAndPosition_AndKeepsTheOldLibrary()
	{
		// Arrange
		DirectoryTemplateProvider provider = ProviderOf(WIDGET_CATALOG, _widgets);
		TemplateSet? before = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND)!.Set;
		_ = _directory.WriteText(WIDGET_FILE, BROKEN_TEMPLATE);

		// Act
		TemplateCatalogException failure = ReloadFailure(provider);

		// Assert
		Assert.Equal(TEMPLATE_ERRORS + "acme_show_widgets.textextract: TX0204 NoStates at 1:1.", failure.Message);
		Assert.NotNull(before);
		Assert.Same(before, provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND)!.Set);
	}

	/// <summary>The message of a failed reload holds neither the path of the directory nor text of the template.</summary>
	[Fact]
	public void Reload_TemplateWithErrors_MessageHoldsNeitherThePathNorTheTemplateText()
	{
		// Arrange
		DirectoryTemplateProvider provider = ProviderOf(WIDGET_CATALOG, _widgets);
		_ = _directory.WriteText(WIDGET_FILE, "textextract 1\n\nfield NAME `SECRETTEXT(`\n\nstate Start\n\tmatch `{{NAME}}` then emit\n");

		// Act
		TemplateCatalogException failure = ReloadFailure(provider);

		// Assert
		Assert.Contains("acme_show_widgets.textextract: TX0309 InvalidFieldPattern at 3:", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("SECRETTEXT", failure.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(_directory.FullPath, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>A catalog with errors fails the reload with the name of the catalog file, and the old library stays.</summary>
	[Fact]
	public void Reload_CatalogWithErrors_ThrowsNamingTheCatalogFile_AndKeepsTheOldLibrary()
	{
		// Arrange
		DirectoryTemplateProvider provider = ProviderOf(WIDGET_CATALOG, _widgets);
		TemplateSet? before = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND)!.Set;
		_ = _directory.WriteText(CATALOG_FILE, BROKEN_CATALOG);

		// Act
		TemplateCatalogException failure = ReloadFailure(provider);

		// Assert
		Assert.Equal("The template catalog of the template directory has errors: index.textextract-catalog: TX2010 CatalogMissingHeader at 1:1.", failure.Message);
		Assert.Same(before, provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND)!.Set);
	}

	/// <summary>A removed directory fails the reload with a fixed text, and the old library still serves.</summary>
	[Fact]
	public void Reload_DirectoryRemoved_Throws_AndKeepsTheOldLibrary()
	{
		// Arrange
		DirectoryTemplateProvider provider = ProviderOf(WIDGET_CATALOG, _widgets, "templates");
		TemplateSet? before = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND)!.Set;
		Directory.Delete(Path.Combine(_directory.FullPath, "templates"), recursive: true);

		// Act
		TemplateCatalogException failure = ReloadFailure(provider);

		// Assert
		Assert.Equal("The template directory does not exist.", failure.Message);
		Assert.Same(before, provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND)!.Set);
	}

	/// <summary>A removed catalog fails the reload with a fixed text, and the old library stays.</summary>
	[Fact]
	public void Reload_CatalogRemoved_Throws_AndKeepsTheOldLibrary()
	{
		// Arrange
		DirectoryTemplateProvider provider = ProviderOf(WIDGET_CATALOG, _widgets);
		TemplateSet? before = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND)!.Set;
		File.Delete(Path.Combine(_directory.FullPath, CATALOG_FILE));

		// Act
		TemplateCatalogException failure = ReloadFailure(provider);

		// Assert
		Assert.Equal("The template catalog of the template directory is missing: index.textextract-catalog.", failure.Message);
		Assert.Same(before, provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND)!.Set);
	}

	/// <summary>A catalog that cannot be read (here, a folder in its place) fails the reload with a fixed text.</summary>
	[Fact]
	public void Reload_CatalogThatCannotBeRead_Throws()
	{
		// Arrange
		_ = Directory.CreateDirectory(Path.Combine(_directory.FullPath, CATALOG_FILE));
		DirectoryTemplateProvider provider = new(_directory.FullPath);

		// Act
		TemplateCatalogException failure = ReloadFailure(provider);

		// Assert
		Assert.Equal("The template catalog of the template directory cannot be read: index.textextract-catalog.", failure.Message);
	}

	/// <summary>A template file that another process holds fails the reload with the name of the file.</summary>
	[Fact]
	public void Reload_TemplateThatCannotBeRead_ThrowsNamingTheFile()
	{
		// Arrange
		DirectoryTemplateProvider provider = ProviderOf(WIDGET_CATALOG, _widgets);
		using FileStream held = new(Path.Combine(_directory.FullPath, WIDGET_FILE), FileMode.Open, FileAccess.ReadWrite, FileShare.None);

		// Act
		TemplateCatalogException failure = ReloadFailure(provider);

		// Assert
		Assert.Equal(TEMPLATE_ERRORS + "acme_show_widgets.textextract: cannot be read.", failure.Message);
	}

	/// <summary>
	/// A template that was removed while the catalog still names it fails the reload, and the old library keeps serving it, although no lookup had read it before it was removed.
	/// </summary>
	[Fact]
	public void Reload_TemplateRemovedThatTheCatalogStillNames_Throws_AndTheOldLibraryStillServesIt()
	{
		// Arrange
		DirectoryTemplateProvider provider = ProviderOf(_twoEntries, _twoTemplates);
		Assert.Equal(_widgetFields, FieldsOf(provider));
		File.Delete(Path.Combine(_directory.FullPath, "more_template.textextract"));

		// Act
		TemplateCatalogException failure = ReloadFailure(provider);

		// Assert
		Assert.Equal(TEMPLATE_ERRORS + "more_template.textextract: TX2014 UnknownTemplate.", failure.Message);
		Assert.Equal(["MORE"], FieldsOf(provider, command: "show more"));
	}

	/// <summary>Templates that cannot be joined in the set of their entry fail the reload, as they fail the lookup of the entry; two entries of the same templates give the problem once.</summary>
	[Fact]
	public void Reload_TemplatesThatCannotBeJoined_ThrowsNamingTheFileAndTheCodeOnce()
	{
		// Arrange
		string catalog = "catalog 1\nentry `lab_os` `show pair` uses first_part, second_part\nentry `lab_os` `show again` uses first_part, second_part\n";
		Dictionary<string, string> parts = new() { ["first_part"] = Part("ONE"), ["second_part"] = Identified("TWO") };
		DirectoryTemplateProvider provider = ProviderOf(catalog, parts);

		// Act
		TemplateCatalogException failure = ReloadFailure(provider);

		// Assert
		Assert.Equal(TEMPLATE_ERRORS + "second_part.textextract: TX2002 SetMissingKey.", failure.Message);
	}

	/// <summary>A set whose member is missing is not built: only the problem of the member is listed.</summary>
	[Fact]
	public void Reload_SetWithAMissingMember_ListsTheMemberOnly()
	{
		// Arrange
		string catalog = "catalog 1\nentry `lab_os` `show pair` uses first_part, absent_part\n";
		DirectoryTemplateProvider provider = ProviderOf(catalog, new Dictionary<string, string> { ["first_part"] = Part("ONE") });

		// Act
		TemplateCatalogException failure = ReloadFailure(provider);

		// Assert
		Assert.Equal(TEMPLATE_ERRORS + "absent_part.textextract: TX2014 UnknownTemplate.", failure.Message);
	}

	/// <summary>A template with warnings and no error is no problem.</summary>
	[Fact]
	public void Reload_TemplateWithWarningsOnly_Succeeds()
	{
		// Arrange
		string template = "textextract 1\n\nfield NAME `\\S+`\nfield UNUSED `\\S+`\n\nstate Start\n\tmatch `{{NAME}}` then emit\n";
		DirectoryTemplateProvider provider = ProviderOf(WIDGET_CATALOG, new Dictionary<string, string> { [WIDGET_TEMPLATE_NAME] = template });

		// Act
		provider.Reload();

		// Assert
		Assert.Contains(provider.GetTemplate(WIDGET_TEMPLATE_NAME).Diagnostics, static diagnostic => diagnostic.Severity == DiagnosticSeverity.Warning);
		Assert.Equal(["NAME", "UNUSED"], FieldsOf(provider));
	}

	private static Exception Refusal(bool accessDenied) => accessDenied ? new UnauthorizedAccessException() : new IOException();

	/// <summary>A catalog whose read is refused, either way a file system refuses, is reported as one that cannot be read.</summary>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Load_CatalogReadThatIsRefused_ReportsThatItCannotBeRead(bool accessDenied)
	{
		// Act
		TemplateCatalogException failure = Assert.Throws<TemplateCatalogException>(() => TemplateStartupValidation.Load(() => throw Refusal(accessDenied), static _ => null, TemplateOptions.Default));

		// Assert
		Assert.Equal("The template catalog of the template directory cannot be read: index.textextract-catalog.", failure.Message);
	}

	/// <summary>A template whose read is refused, either way a file system refuses, is reported by its file name.</summary>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Load_TemplateReadThatIsRefused_ReportsTheFile(bool accessDenied)
	{
		// Act
		TemplateCatalogException failure = Assert.Throws<TemplateCatalogException>(() => TemplateStartupValidation.Load(static () => WIDGET_CATALOG, _ => throw Refusal(accessDenied), TemplateOptions.Default));

		// Assert
		Assert.Equal(TEMPLATE_ERRORS + "acme_show_widgets.textextract: cannot be read.", failure.Message);
	}

	/// <summary>The message lists five problems in the order of the catalog and counts the rest; a template that two entries name is listed once.</summary>
	[Fact]
	public void Reload_MoreProblemsThanAreListed_ListsFiveInCatalogOrderAndCountsTheRest()
	{
		// Arrange
		string catalog = Catalog(
			("lab_os", "one", "g1"), ("lab_os", "two", "g2"), ("lab_os", "three", "g3"), ("lab_os", "four", "g4"), ("lab_os", "five", "g5"), ("lab_os", "six", "g6"), ("lab_os", "again", "g1"), ("lab_os", "seven", "g7"));
		DirectoryTemplateProvider provider = ProviderOf(catalog, new Dictionary<string, string>());

		// Act
		TemplateCatalogException failure = ReloadFailure(provider);

		// Assert
		Assert.Equal(
			TEMPLATE_ERRORS + "g1.textextract: TX2014 UnknownTemplate; g2.textextract: TX2014 UnknownTemplate; g3.textextract: TX2014 UnknownTemplate; g4.textextract: TX2014 UnknownTemplate; g5.textextract: TX2014 UnknownTemplate; and 2 more.",
			failure.Message);
	}

	/// <summary>A reload reads the templates with the options of the provider: a limit that the provider holds applies.</summary>
	[Fact]
	public void Reload_TemplateOverALimitOfTheProvider_Throws()
	{
		// Arrange
		_ = _directory.WriteCollection(WIDGET_CATALOG, _widgets);
		DirectoryTemplateProvider provider = new(_directory.FullPath, TemplateOptions.Default with { Limits = TemplateLimits.Default with { MaxFields = 1 } });

		// Act
		TemplateCatalogException failure = ReloadFailure(provider);

		// Assert
		Assert.Contains("acme_show_widgets.textextract: TX0110 TooManyFields", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>A failed reload does not stop a later one: after the file is fixed the next call succeeds and serves it.</summary>
	[Fact]
	public void Reload_AfterAFailedReload_SucceedsOnceTheFilesAreFixed()
	{
		// Arrange
		DirectoryTemplateProvider provider = ProviderOf(WIDGET_CATALOG, _widgets);
		Assert.Equal(_widgetFields, FieldsOf(provider));
		_ = _directory.WriteText(WIDGET_FILE, BROKEN_TEMPLATE);
		_ = ReloadFailure(provider);
		_ = _directory.WriteText(WIDGET_FILE, Identified("FIXED"));

		// Act
		provider.Reload();

		// Assert
		Assert.Equal(["FIXED"], FieldsOf(provider));
	}

	#endregion

	#region Reload and lookups at the same time

	private static string Part(string field) => "textextract 1\n\nfield ID `\\d+` key\nfield " + field + " `\\S+`\n\nstate Start\n\tmatch `{{ID}}\\s+{{" + field + "}}` then emit\n";

	/// <summary>The reload reads the whole set: a file of it that is rewritten afterwards, before any lookup asked for the set, does not mix into what the reload read.</summary>
	[Fact]
	public void Reload_FileOfASetRewrittenAfterwards_ServesTheSetThatTheReloadRead()
	{
		// Arrange
		string catalog = "catalog 1\nentry `lab_os` `show pair` uses first_part, second_part\n";
		DirectoryTemplateProvider provider = ProviderOf(catalog, new Dictionary<string, string> { ["first_part"] = Part("ONE_A"), ["second_part"] = Part("TWO_A") });
		provider.Reload();
		_ = _directory.WriteText("second_part.textextract", Part("TWO_B"));

		// Act
		IReadOnlyList<string> fields = FieldsOf(provider, PAIR_PLATFORM, PAIR_COMMAND);

		// Assert
		Assert.Equal(["ID", "ONE_A", "TWO_A"], fields);
	}

	/// <summary>While the directory is rewritten and reloaded again and again, every lookup gets the two templates of one version, never one of each.</summary>
	[Fact]
	public void Reload_DuringLookups_EveryLookupSeesOneWholeVersion()
	{
		// Arrange
		string catalog = "catalog 1\nentry `lab_os` `show pair` uses first_part, second_part\n";
		void WriteVersion(string version) => _ = _directory.WriteCollection(catalog, new Dictionary<string, string> { ["first_part"] = Part("ONE_" + version), ["second_part"] = Part("TWO_" + version) });
		WriteVersion("A");
		DirectoryTemplateProvider provider = new(_directory.FullPath);
		_ = FieldsOf(provider, PAIR_PLATFORM, PAIR_COMMAND);
		using ManualResetEventSlim done = new(false);

		// Act: the first thread rewrites and reloads, the others look up until it is done.
		string[] seen = ConcurrentRunner.Run(5, index =>
		{
			if (index == 0)
			{
				try
				{
					// An odd number of rounds, so that the last version is not the one the provider started with.
					for (int round = 1; round <= 41; round++)
					{
						WriteVersion(round % 2 == 0 ? "A" : "B");
						provider.Reload();
					}
				}
				finally
				{
					done.Set();
				}

				return string.Empty;
			}

			HashSet<string> shapes = new(StringComparer.Ordinal);
			do
			{
				LibraryLookup lookup = provider.Find(PAIR_PLATFORM, PAIR_COMMAND)!;
				_ = shapes.Add(lookup.Succeeded ? string.Join(',', lookup.Set!.FieldNames) : "failed");
			}
			while (!done.IsSet);

			return string.Join('|', shapes);
		});

		// Assert
		string[] versions = ["ID,ONE_A,TWO_A", "ID,ONE_B,TWO_B"];
		Assert.All(seen.Skip(1), shapes => Assert.All(shapes.Split('|'), shape => Assert.Contains(shape, versions)));
		Assert.Equal(["ID", "ONE_B", "TWO_B"], FieldsOf(provider, PAIR_PLATFORM, PAIR_COMMAND));
	}

	/// <summary>A reload that is made while the first lookup is still building the library wins: the library of the first lookup never replaces the reloaded one.</summary>
	[Fact]
	public void Reload_WhileTheFirstLookupBuildsTheLibrary_KeepsTheReloadedLibrary()
	{
		// Arrange
		using ManualResetEventSlim reading = new(false);
		using ManualResetEventSlim release = new(false);
		LazyTemplateLibrary library = new(
			"the test source",
			() =>
			{
				reading.Set();
				_ = release.Wait(TimeSpan.FromSeconds(30));
				return EMPTY_CATALOG;
			},
			static _ => null,
			TemplateOptions.Default);
		TemplateLibrary reloaded = Library(EMPTY_CATALOG, new Dictionary<string, string>());
		Thread first = new(() => _ = library.Get()) { IsBackground = true };
		Thread reload = new(() => library.Reload(() => reloaded)) { IsBackground = true };

		// Act
		first.Start();
		Assert.True(reading.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
		reload.Start();
		_ = reload.Join(TimeSpan.FromMilliseconds(500));
		release.Set();
		Assert.True(first.Join(TimeSpan.FromSeconds(30)));
		Assert.True(reload.Join(TimeSpan.FromSeconds(30)));

		// Assert
		Assert.Same(reloaded, library.Get());
	}

	/// <summary>Two reloads do not overtake each other: the one that was called second waits for the first and its library stays.</summary>
	[Fact]
	public void Reload_CalledWhileAnotherReloadStillReads_RunsAfterIt()
	{
		// Arrange
		using ManualResetEventSlim reading = new(false);
		using ManualResetEventSlim release = new(false);
		LazyTemplateLibrary library = new("the test source", static () => EMPTY_CATALOG, static _ => null, TemplateOptions.Default);
		TemplateLibrary older = Library(EMPTY_CATALOG, new Dictionary<string, string>());
		TemplateLibrary newer = Library(EMPTY_CATALOG, new Dictionary<string, string>());
		Thread first = new(() => library.Reload(() =>
		{
			reading.Set();
			_ = release.Wait(TimeSpan.FromSeconds(30));
			return older;
		}))
		{ IsBackground = true };
		Thread second = new(() => library.Reload(() => newer)) { IsBackground = true };

		// Act
		first.Start();
		Assert.True(reading.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
		second.Start();
		_ = second.Join(TimeSpan.FromMilliseconds(500));
		release.Set();
		Assert.True(first.Join(TimeSpan.FromSeconds(30)));
		Assert.True(second.Join(TimeSpan.FromSeconds(30)));

		// Assert
		Assert.Same(newer, library.Get());
	}

	#endregion
}
