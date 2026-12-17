// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;

namespace GoldBull.NetTiller.Templates.TextExtract.Providers;

public sealed partial class DirectoryTemplateProviderReloadTests
{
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
