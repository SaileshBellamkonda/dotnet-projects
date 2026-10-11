// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Shared;
using static GoldBull.TextExtract.Shared.DiagnosticFormat;
using static GoldBull.TextExtract.Shared.TemplateTexts;
using static GoldBull.TextExtract.Shared.ThreadRunner;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Library;

/// <summary>
/// Tests of the thread safety and the re-entrancy of <see cref="TemplateLibrary"/> (section 8.7 of the TextExtract specification): all members are safe for concurrent
/// use; the source is called while the library holds no lock, so it may call back into the library, even for the same name; threads
/// that race for an uncached name may all call the source, and every caller gets the first result published. Every wait has a time
/// limit, so a deadlock fails the test.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "Test code: xUnit1030 forbids ConfigureAwait(false) in test methods.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class LibraryConcurrencyTests
{
	private const int THREADS = 12;

	private static readonly TimeSpan WAIT = TimeSpan.FromSeconds(30);

	private const string PRESENT = """
		textextract 1
		field ID `\d+` key
		field NAME `\S+`
		state Start
				match `{{ID}}\s+{{NAME}}` then emit
		""";

	private const string BROKEN = """
		textextract 1
		field ID `\d+`
		""";

	/// <summary>Threads that ask for the same uncached name at the same moment all call the source (it is called with no lock held, or they could not all be inside it), and all return the first result published.</summary>
	[Fact]
	public void GetTemplate_ManyThreadsOnTheSameUncachedName_AllReturnTheSameResult()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("t", PRESENT);
		TemplateLibrary library = source.CreateLibrary("catalog 1\nentry `p` `c` uses t");
		using Barrier inside = new(THREADS);
		int stuck = 0;
		source.OnCall = (_, ordinal) =>
		{
			if (ordinal <= THREADS && !inside.SignalAndWait(TimeSpan.FromSeconds(20)))
			{
				Interlocked.Increment(ref stuck);
			}
		};
		TemplateParseResult[] results = new TemplateParseResult[THREADS];

		// Act
		Run(THREADS, thread => results[thread] = library.GetTemplate("t"));

		// Assert
		Assert.Equal(0, Volatile.Read(ref stuck));
		Assert.All(results, static result => Assert.True(result.Succeeded));
		Assert.Single(results.Select(static result => result.Template).Distinct(ReferenceEqualityComparer.Instance));
		Assert.Equal(THREADS, source.CountOf("t"));
		Assert.Same(results[0].Template, library.GetTemplate("t").Template);
		Assert.Equal(THREADS, source.CountOf("t"));
	}

	/// <summary>Threads that race to look up the same entry get sets built from the same templates, and the entry is cached afterwards.</summary>
	[Fact]
	public void Find_ManyThreadsOnTheSameEntry_AllUseTheSameTemplates()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("a", PRESENT).Add("b", KEYED_ID_IP);
		TemplateLibrary library = source.CreateLibrary("catalog 1\nentry `p` `c` uses a, b");
		using Barrier inside = new(THREADS);
		int stuck = 0;
		source.OnCall = (name, ordinal) =>
		{
			if (name == "a" && ordinal <= THREADS && !inside.SignalAndWait(TimeSpan.FromSeconds(20)))
			{
				Interlocked.Increment(ref stuck);
			}
		};
		LibraryLookup?[] lookups = new LibraryLookup?[THREADS];

		// Act
		Run(THREADS, thread => lookups[thread] = library.Find("p", "c"));

		// Assert
		Assert.Equal(0, Volatile.Read(ref stuck));
		foreach (LibraryLookup? lookup in lookups)
		{
			Assert.NotNull(lookup);
			Assert.True(lookup.Succeeded, Describe(lookup.Diagnostics));
			Assert.Equal("a:b", lookup.Set!.Name);
			Assert.Same(lookups[0]!.Set!.Templates[0], lookup.Set.Templates[0]);
			Assert.Same(lookups[0]!.Set!.Templates[1], lookup.Set.Templates[1]);
		}

		LibraryLookup later = library.Find("p", "c")!;
		LibraryLookup latest = library.Find("p", "c")!;
		Assert.Same(later.Set, latest.Set);
		Assert.Equal(THREADS, source.CountOf("a"));
		Assert.InRange(source.CountOf("b"), 1, THREADS);
	}

	/// <summary>While one thread is inside the source, other threads can use the library for other names: the library holds no lock around the source.</summary>
	[Fact]
	public async Task Library_WhileAThreadIsInsideTheSource_OtherCallsComplete()
	{
		// Arrange
		using ManualResetEventSlim entered = new(false);
		using ManualResetEventSlim release = new(false);
		RecordingSource source = new RecordingSource().Add("slow", PRESENT).Add("fast", PRESENT).Add("other", KEYED_ID_IP);
		TemplateLibrary library = source.CreateLibrary("catalog 1\nentry `p` `c` uses other\nentry `p` `d` uses fast");
		bool released = true;
		source.OnCall = (name, _) =>
		{
			if (name == "slow")
			{
				entered.Set();
				released = release.Wait(WAIT);
			}
		};

		// Act
		Task<TemplateParseResult> slow = Task.Run(() => library.GetTemplate("slow"), TestContext.Current.CancellationToken);
		Assert.True(entered.Wait(WAIT, TestContext.Current.CancellationToken), "The source was not called.");
		Task<TemplateParseResult> fast = Task.Run(() => library.GetTemplate("fast"), TestContext.Current.CancellationToken);
		Task<LibraryLookup?> lookup = Task.Run(() => library.Find("p", "c"), TestContext.Current.CancellationToken);
		TemplateParseResult fastResult = await fast.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
		LibraryLookup? lookupResult = await lookup.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
		release.Set();
		TemplateParseResult slowResult = await slow.WaitAsync(WAIT, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(released);
		Assert.True(fastResult.Succeeded);
		Assert.True(lookupResult!.Succeeded);
		Assert.True(slowResult.Succeeded);
	}

	/// <summary>The source may call back for the same name: the nested call reads the source again, publishes first, and the outer call returns what was published.</summary>
	[Fact]
	public async Task GetTemplate_SourceCallsBackForTheSameName_NestedResultIsTheOneKept()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("t", PRESENT);
		TemplateLibrary library = source.CreateLibrary("catalog 1\nentry `p` `c` uses t");
		TemplateParseResult? nested = null;
		source.OnCall = (name, ordinal) =>
		{
			if (ordinal == 1)
			{
				nested = library.GetTemplate(name);
			}
		};

		// Act
		TemplateParseResult outer = await Task.Run(() => library.GetTemplate("t"), TestContext.Current.CancellationToken).WaitAsync(WAIT, TestContext.Current.CancellationToken);

		// Assert
		Assert.NotNull(nested);
		Assert.True(nested.Succeeded);
		Assert.True(outer.Succeeded);
		Assert.Same(nested.Template, outer.Template);
		Assert.Equal(2, source.CountOf("t"));
		Assert.Same(outer.Template, library.GetTemplate("t").Template);
		Assert.Equal(2, source.CountOf("t"));
	}

	/// <summary>The source may call back for another name, from <c>GetTemplate</c> and from <c>Find</c>.</summary>
	[Fact]
	public async Task Library_SourceCallsBackForOtherNamesAndEntries_Works()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("a", PRESENT).Add("b", KEYED_ID_IP);
		TemplateLibrary library = source.CreateLibrary("catalog 1\nentry `p` `one` uses a\nentry `p` `two` uses b");
		TemplateParseResult? other = null;
		LibraryLookup? inner = null;
		source.OnCall = (name, _) =>
		{
			if (name == "a")
			{
				other = library.GetTemplate("b");
				inner = library.Find("p", "two");
			}
		};

		// Act
		LibraryLookup? outer = await Task.Run(() => library.Find("p", "one"), TestContext.Current.CancellationToken).WaitAsync(WAIT, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(outer!.Succeeded);
		Assert.Equal("a", outer.Set!.Name);
		Assert.NotNull(other);
		Assert.True(other.Succeeded);
		Assert.NotNull(inner);
		Assert.True(inner.Succeeded);
		Assert.Equal("b", inner.Set!.Name);
		Assert.Equal(1, source.CountOf("b"));
	}

	/// <summary>The source may call back for the lookup of its own entry: no deadlock, both lookups succeed, and the entry is cached afterwards.</summary>
	[Fact]
	public async Task Find_SourceCallsBackForTheSameEntry_BothLookupsSucceed()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("a", PRESENT).Add("b", KEYED_ID_IP);
		TemplateLibrary library = source.CreateLibrary("catalog 1\nentry `p` `c` uses a, b");
		LibraryLookup? nested = null;
		source.OnCall = (name, ordinal) =>
		{
			if (name == "a" && ordinal == 1)
			{
				nested = library.Find("p", "c");
			}
		};

		// Act
		LibraryLookup? outer = await Task.Run(() => library.Find("p", "c"), TestContext.Current.CancellationToken).WaitAsync(WAIT, TestContext.Current.CancellationToken);

		// Assert
		Assert.NotNull(nested);
		Assert.True(nested.Succeeded, Describe(nested.Diagnostics));
		Assert.True(outer!.Succeeded);
		Assert.Equal(nested.Set!.Name, outer.Set!.Name);
		Assert.Same(library.Find("p", "c")!.Set, library.Find("p", "c")!.Set);
	}

	/// <summary>Many threads that use all the members on a mix of good, missing and broken templates get the diagnostics of a single thread, and the source is asked for each name at most once per thread.</summary>
	[Fact]
	public void Library_ManyThreadsOnAMixOfEntries_AgreeWithASingleThread()
	{
		// Arrange
		const string CATALOG = """
			catalog 1
			entry `p` `good` uses good, good2
			entry `p` `missing` uses good, absent
			entry `p` `broken` uses broken
			entry `p` `nokey` uses good, unkeyed
			""";
		RecordingSource Build() => new RecordingSource()
			.Add("good", PRESENT)
			.Add("good2", KEYED_ID_IP)
			.Add("broken", BROKEN)
			.Add("unkeyed", UNKEYED_CODE_IP);
		string[] commands = ["good", "missing", "broken", "nokey", "unknown"];
		TemplateLibrary reference = Build().CreateLibrary(CATALOG);
		string[][] expected = [.. commands.Select(command => reference.Find("p", command) is { } lookup ? Render(lookup.Diagnostics) : ["null"])];
		RecordingSource source = Build();
		TemplateLibrary shared = source.CreateLibrary(CATALOG);
		string[] names = ["good", "good2", "broken", "unkeyed", "absent"];

		// Act & Assert
		Run(
			THREADS,
			thread =>
			{
				for (int round = 0; round < 50; round++)
				{
					int index = (round + thread) % commands.Length;
					LibraryLookup? lookup = shared.Find("p", commands[index]);
					string[] actual = lookup is null ? ["null"] : Render(lookup.Diagnostics);
					Assert.Equal(expected[index], actual);
					Assert.Equal(lookup?.Succeeded == true, lookup?.Set is not null);
					Assert.NotNull(shared.GetTemplate(names[(round + thread) % names.Length]));
				}
			});
		foreach (string name in names)
		{
			Assert.InRange(source.CountOf(name), 1, THREADS);
		}
	}
}
