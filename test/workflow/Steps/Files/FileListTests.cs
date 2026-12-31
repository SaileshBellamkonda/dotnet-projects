// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Workflow.Steps.Files;

/// <summary>Tests of <c>Files/List</c>. No more entries are returned than the limit, and links to folders are not followed.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FileListTests
{
	[Fact]
	public async Task List_GivesTheEntriesOfTheFolder()
	{
		using FilesStepsHost host = new();
		string file = FilesStepsHost.Put(host.Root, "a.txt", "abc");
		FilesStepsHost.Put(host.Root, Path.Join("sub", "b.txt"));

		FileListResultV1 result = await host.ListAsync(host.Root).ConfigureAwait(true);

		Assert.False(result.Truncated);
		Assert.Equal(["a.txt", "sub"], result.Entries.Select(static entry => entry.Name).Order(StringComparer.Ordinal));
		FileEntryV1 listed = result.Entries.Single(static entry => !entry.IsDirectory);
		Assert.Equal(file, listed.FullPath);
		Assert.Equal(3, listed.Size);
		Assert.Equal(new DateTimeOffset(File.GetLastWriteTimeUtc(file), TimeSpan.Zero), listed.ModifiedAt);
		Assert.Equal(0, result.Entries.Single(static entry => entry.IsDirectory).Size);
	}

	[Theory]
	[InlineData(false, null, "a.txt,c.log,sub")]
	[InlineData(true, null, "a.txt,b.txt,c.log,sub")]
	[InlineData(false, "*.txt", "a.txt")]
	[InlineData(true, "*.txt", "a.txt,b.txt")]
	[InlineData(false, "?.log", "c.log")]
	public async Task List_FollowsPatternAndRecursion(bool recursive, string? pattern, string names)
	{
		ArgumentNullException.ThrowIfNull(names);
		using FilesStepsHost host = new();
		FilesStepsHost.Put(host.Root, "a.txt");
		FilesStepsHost.Put(host.Root, "c.log");
		FilesStepsHost.Put(host.Root, Path.Join("sub", "b.txt"));

		FileListResultV1 result = await host.ListAsync(host.Root, pattern, recursive).ConfigureAwait(true);

		Assert.Equal(names.Split(','), result.Entries.Select(static entry => entry.Name).Order(StringComparer.Ordinal));
	}

	[Fact]
	public async Task List_PatternInAnotherCase_MatchesOnWindows()
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), "Elsewhere a pattern tells the cases apart.");
		using FilesStepsHost host = new();
		FilesStepsHost.Put(host.Root, "a.txt");
		FilesStepsHost.Put(host.Root, "c.log");

		FileListResultV1 result = await host.ListAsync(host.Root, "A.TXT").ConfigureAwait(true);

		Assert.Equal(["a.txt"], result.Entries.Select(static entry => entry.Name));
	}

	[Theory]
	[InlineData(3, null, 3, false)]
	[InlineData(2, null, 2, true)]
	[InlineData(2, 100, 2, true)]
	[InlineData(3, 1, 1, true)]
	public async Task List_StopsAtTheLimit(int limit, int? maxEntries, int count, bool truncated)
	{
		using FilesStepsHost host = new(options => options.MaxListEntries = limit);
		foreach (string name in new[] { "a", "b", "c" })
		{
			FilesStepsHost.Put(host.Root, name);
		}

		FileListResultV1 result = await host.ListAsync(host.Root, maxEntries: maxEntries).ConfigureAwait(true);

		Assert.Equal(count, result.Entries.Count);
		Assert.Equal(truncated, result.Truncated);
	}

	// A pattern that matches little or nothing must not walk a tree of any size, so what is looked at is limited as well
	[Theory]
	[InlineData(3, 0, false)]
	[InlineData(2, 0, true)]
	public async Task List_StopsAfterTheMostEntriesItMayLookAt(int limit, int count, bool truncated)
	{
		using FilesStepsHost host = new(options => options.MaxListVisitedEntries = limit);
		foreach (string name in new[] { "a", "b", "c" })
		{
			FilesStepsHost.Put(host.Root, name);
		}

		FileListResultV1 result = await host.ListAsync(host.Root, pattern: "none").ConfigureAwait(true);

		Assert.Equal(count, result.Entries.Count);
		Assert.Equal(truncated, result.Truncated);
	}

	[Theory]
	[InlineData("a.txt", null)]
	[InlineData("missing", null)]
	[InlineData(".", 0)]
	public async Task List_WithARequestThatCannotBeRun_Fails(string name, int? maxEntries)
	{
		using FilesStepsHost host = new();
		FilesStepsHost.Put(host.Root, "a.txt");

		await Assert.ThrowsAsync<StepFailureException>(() => host.ListAsync(Path.Join(host.Root, name), maxEntries: maxEntries)).ConfigureAwait(true);
	}

	[Fact]
	public async Task List_Recursive_DoesNotEnterALinkedFolder()
	{
		using FilesStepsHost host = new();
		FilesStepsHost.Put(host.Outside, "secret.txt");
		FilesStepsHost.LinkFolder(Path.Join(host.Root, "link"), host.Outside);

		FileListResultV1 result = await host.ListAsync(host.Root, recursive: true).ConfigureAwait(true);

		Assert.DoesNotContain(result.Entries, static entry => entry.Name == "secret.txt");
	}
}
