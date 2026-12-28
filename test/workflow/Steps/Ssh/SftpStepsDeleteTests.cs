// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>
/// Tests of <c>Sftp/Delete</c> against a fake server with links: what is removed and what survives, that nothing is removed when a
/// rule refuses the request, and what happens when the tree changes while the step runs.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SftpStepsDeleteTests : IDisposable
{
	private readonly FakeSftpTree _server = new();
	private readonly SshOptions _options = SftpStepsHost.Options();

	// The tree that is deleted, and beside it what its links lead to
	public SftpStepsDeleteTests()
		=> _server
			.File("/srv/outside/keep.txt")
			.File("/srv/outside/deep/keep.txt")
			.File("/srv/in/a.csv")
			.File("/srv/in/sub/b.csv")
			.Folder("/srv/in/sub/empty")
			.Link("/srv/in/to-file", "../outside/keep.txt")
			.Link("/srv/in/sub/to-folder", "/srv/outside")
			.Link("/srv/in/sub/broken", "no-folder/nothing")
			.Link("/srv/shortcut", "outside");

	[Theory]
	[InlineData("in/a.csv")]
	[InlineData("in/a.csv/")]
	[InlineData("/srv/in/a.csv")]
	public async Task DeleteV1Async_File_IsRemovedOnce(string path)
	{
		SftpDeleteResultV1 first = await DeleteAsync(new SftpDeleteRequestV1(path)).ConfigureAwait(true);
		SftpDeleteResultV1 second = await DeleteAsync(new SftpDeleteRequestV1(path)).ConfigureAwait(true);

		Assert.True(first.Deleted);
		Assert.False(second.Deleted);
		Assert.False(_server.Has("/srv/in/a.csv"));
		Assert.Equal(["delete /srv/in/a.csv"], _server.Changes);
	}

	[Theory]
	[InlineData("in/to-file", "/srv/in/to-file")]
	[InlineData("in/to-file/", "/srv/in/to-file")]
	[InlineData("in/sub/to-folder", "/srv/in/sub/to-folder")]
	[InlineData("in/sub/broken", "/srv/in/sub/broken")]
	[InlineData("shortcut", "/srv/shortcut")]
	public async Task DeleteV1Async_Link_RemovesTheLinkOnly(string path, string removed)
	{
		SftpDeleteResultV1 result = await DeleteAsync(new SftpDeleteRequestV1(path, Recursive: true)).ConfigureAwait(true);

		Assert.True(result.Deleted);
		Assert.Equal([$"delete {removed}"], _server.Changes);
		AssertOutsideSurvives();
	}

	[Fact]
	public async Task DeleteV1Async_Recursive_RemovesTheTreeAndNoTargetOfALink()
	{
		SftpDeleteResultV1 result = await DeleteAsync(new SftpDeleteRequestV1("in", Recursive: true)).ConfigureAwait(true);

		Assert.True(result.Deleted);
		Assert.False(_server.Has("/srv/in"));
		Assert.Equal(8, _server.Changes.Count);
		AssertOutsideSurvives();
	}

	// As rm does: links on the way to the path are followed
	[Theory]
	[InlineData("shortcut/keep.txt", false, "/srv/outside/keep.txt")]
	[InlineData("shortcut/deep", true, "/srv/outside/deep")]
	public async Task DeleteV1Async_PathInsideALinkedFolder_DeletesInTheFolderItLeadsTo(string path, bool recursive, string removed)
	{
		SftpDeleteResultV1 result = await DeleteAsync(new SftpDeleteRequestV1(path, recursive)).ConfigureAwait(true);

		Assert.True(result.Deleted);
		Assert.False(_server.Has(removed));
		Assert.Equal("../outside/keep.txt", _server.Target("/srv/in/to-file"));
		Assert.Equal("outside", _server.Target("/srv/shortcut"));
	}

	[Theory]
	[InlineData("in/missing")]
	[InlineData("missing/a.csv")]
	[InlineData("in/a.csv/below")]
	[InlineData("in/sub/broken/below")]
	public async Task DeleteV1Async_Missing_IsASuccessThatDeletedNothing(string path)
	{
		SftpDeleteResultV1 result = await DeleteAsync(new SftpDeleteRequestV1(path, Recursive: true)).ConfigureAwait(true);

		Assert.False(result.Deleted);
		Assert.Empty(_server.Changes);
	}

	[Fact]
	public async Task DeleteV1Async_MissingThatIsNotIgnored_Fails()
	{
		StepFailureException failure = await FailAsync(new SftpDeleteRequestV1("in/missing", IgnoreMissing: false)).ConfigureAwait(true);

		Assert.Contains("does not exist", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task DeleteV1Async_FolderThatIsNotEmpty_NeedsRecursive()
	{
		StepFailureException failure = await FailAsync(new SftpDeleteRequestV1("in")).ConfigureAwait(true);

		Assert.Contains("not empty", failure.Message, StringComparison.Ordinal);
		Assert.Empty(_server.Changes);
	}

	[Fact]
	public async Task DeleteV1Async_EmptyFolder_IsRemovedWithoutRecursive()
	{
		SftpDeleteResultV1 result = await DeleteAsync(new SftpDeleteRequestV1("in/sub/empty")).ConfigureAwait(true);

		Assert.True(result.Deleted);
		Assert.False(_server.Has("/srv/in/sub/empty"));
	}

	[Theory]
	[InlineData("/", "root")]
	[InlineData("//", "root")]
	[InlineData(".", "'.' or '..'")]
	[InlineData("..", "'.' or '..'")]
	[InlineData("./in", "'.' or '..'")]
	[InlineData("in/..", "'.' or '..'")]
	[InlineData("in/./a.csv", "'.' or '..'")]
	[InlineData("/srv/in/../..", "'.' or '..'")]
	[InlineData("in\\..\\..", "'.' or '..'")]
	[InlineData("in/a\0.csv", "null character")]
	public async Task DeleteV1Async_PathThatCouldReachElsewhere_FailsBeforeConnecting(string path, string reason)
	{
		StepFailureException failure = await Assert
			.ThrowsAsync<StepFailureException>(() => SftpStepsHost.NeverConnects(_options)
				.DeleteV1Async(new SftpDeleteRequestV1(path, Recursive: true), TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		Assert.Contains(reason, failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("")]
	[InlineData("  ")]
	public async Task DeleteV1Async_BlankPath_Throws(string path)
		=> _ = await Assert
			.ThrowsAsync<ArgumentException>(() => SftpStepsHost.NeverConnects(_options)
				.DeleteV1Async(new SftpDeleteRequestV1(path), TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

	// The tree under "in" holds seven entries, the folders included
	[Fact]
	public async Task DeleteV1Async_Recursive_OverTheLimit_DeletesNothing()
	{
		_options.MaxDeleteEntries = 6;

		StepFailureException failure = await FailAsync(new SftpDeleteRequestV1("in", Recursive: true)).ConfigureAwait(true);

		Assert.Contains("more than 6 entries", failure.Message, StringComparison.Ordinal);
		Assert.Contains("nothing was deleted", failure.Message, StringComparison.Ordinal);
		Assert.Empty(_server.Changes);
	}

	[Fact]
	public async Task DeleteV1Async_Recursive_AtTheLimit_Deletes()
	{
		_options.MaxDeleteEntries = 7;

		SftpDeleteResultV1 result = await DeleteAsync(new SftpDeleteRequestV1("in", Recursive: true)).ConfigureAwait(true);

		Assert.True(result.Deleted);
	}

	[Fact]
	public async Task DeleteV1Async_Recursive_EndlessFolder_StopsReadingAndDeletesNothing()
	{
		_options.MaxDeleteEntries = 20;
		_server.Endless = "/srv/in/sub";

		StepFailureException failure = await FailAsync(new SftpDeleteRequestV1("in", Recursive: true)).ConfigureAwait(true);

		Assert.Contains("more than 20 entries", failure.Message, StringComparison.Ordinal);
		Assert.True(_server.EndlessRead <= 21);
		Assert.Empty(_server.Changes);
	}

	[Fact]
	public async Task DeleteV1Async_NameAmongTooManyEntries_Fails()
	{
		_options.MaxListVisitedEntries = 20;
		_server.Endless = "/srv/in";

		StepFailureException failure = await FailAsync(new SftpDeleteRequestV1("in/a.csv")).ConfigureAwait(true);

		Assert.Contains("MaxListVisitedEntries", failure.Message, StringComparison.Ordinal);
		Assert.True(_server.EndlessRead <= 20);
		Assert.Empty(_server.Changes);
	}

	[Fact]
	public async Task DeleteV1Async_Recursive_CutOff_RunsAgain()
	{
		int removed = 0;
		_server.Before = (operation, _) =>
		{
			if (operation == "delete" && ++removed == 4)
			{
				throw new SshException("Connection lost");
			}
		};

		_ = await FailAsync(new SftpDeleteRequestV1("in", Recursive: true)).ConfigureAwait(true);
		_server.Before = null;
		SftpDeleteResultV1 again = await DeleteAsync(new SftpDeleteRequestV1("in", Recursive: true)).ConfigureAwait(true);

		Assert.True(again.Deleted);
		Assert.False(_server.Has("/srv/in"));
		AssertOutsideSurvives();
	}

	// After the tree was read, a folder of it is swapped for a link to a folder that holds the same names
	[Fact]
	public async Task DeleteV1Async_Recursive_FolderSwappedForALinkBeforeItIsEmptied_StopsThere()
	{
		_ = _server.File("/srv/victim/b.csv", "victim").Folder("/srv/victim/empty").Link("/srv/victim/to-folder", "x").Link("/srv/victim/broken", "y");
		bool swapped = false;
		_server.Before = (operation, path) =>
		{
			// The check of the folder right before the first removal inside it
			if (!swapped && operation == "find" && path == "/srv/in/sub")
			{
				swapped = true;
				_server.Remove("/srv/in/sub");
				_ = _server.Link("/srv/in/sub", "/srv/victim");
			}
		};

		StepFailureException failure = await FailAsync(new SftpDeleteRequestV1("in", Recursive: true)).ConfigureAwait(true);

		Assert.True(swapped);
		Assert.Contains("changed while the step ran", failure.Message, StringComparison.Ordinal);
		Assert.Equal("victim", _server.Content("/srv/victim/b.csv"));
		Assert.True(_server.Has("/srv/victim/empty"));
		Assert.DoesNotContain(_server.Changes, static change => change.Contains("/srv/in/sub/", StringComparison.Ordinal));
	}

	[Fact]
	public async Task DeleteV1Async_Recursive_FolderSwappedForALinkWhileTheTreeIsRead_DeletesNothing()
	{
		_server.Before = (operation, path) =>
		{
			if (operation == "list" && path == "/srv/in/sub" && _server.Target("/srv/in/sub") is null)
			{
				_server.Remove("/srv/in/sub");
				_ = _server.Link("/srv/in/sub", "/srv/outside");
			}
		};

		StepFailureException failure = await FailAsync(new SftpDeleteRequestV1("in", Recursive: true)).ConfigureAwait(true);

		Assert.Contains("changed while the step ran", failure.Message, StringComparison.Ordinal);
		Assert.Empty(_server.Changes);
		AssertOutsideSurvives();
	}

	[Fact]
	public async Task DeleteV1Async_EntryThatIsGoneByThen_IsPassedOver()
	{
		_server.Before = (operation, path) =>
		{
			if (operation == "delete" && path == "/srv/in/a.csv")
			{
				_server.Remove("/srv/in/a.csv");
			}
		};

		SftpDeleteResultV1 result = await DeleteAsync(new SftpDeleteRequestV1("in", Recursive: true)).ConfigureAwait(true);

		Assert.True(result.Deleted);
		Assert.False(_server.Has("/srv/in"));
	}

	public void Dispose() => _server.Dispose();

	private void AssertOutsideSurvives()
	{
		Assert.Equal("content", _server.Content("/srv/outside/keep.txt"));
		Assert.Equal("content", _server.Content("/srv/outside/deep/keep.txt"));
	}

	private Task<SftpDeleteResultV1> DeleteAsync(SftpDeleteRequestV1 request)
		=> SftpStepsHost.Over(_options, _server).DeleteV1Async(request, TestContext.Current.CancellationToken);

	private Task<StepFailureException> FailAsync(SftpDeleteRequestV1 request)
		=> Assert.ThrowsAsync<StepFailureException>(() => DeleteAsync(request));
}
