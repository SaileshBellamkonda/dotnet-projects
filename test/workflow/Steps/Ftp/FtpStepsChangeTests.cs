// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>
/// <c>Ftp/Move</c>, <c>Ftp/Delete</c> and <c>Ftp/CreateDirectory</c>. As the SFTP steps: each may run again, a recursive delete is bounded
/// and off by default, and a link is never followed by a delete.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FtpStepsChangeTests
{
	private readonly FakeFtpConnection _server = new FakeFtpConnection()
		.File("/in/a.csv", "new")
		.File("/done/old.csv", "old")
		.File("/in/sub/c.csv")
		.Link("/in/sub/shortcut", "/keep")
		.File("/keep/d.csv");

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public async Task Move_AFile_RenamesIt()
	{
		FtpMoveResultV1 result = await MoveAsync("/in/a.csv", "/done/a.csv").ConfigureAwait(true);

		Assert.Equal(("/done/a.csv", false), (result.Destination, result.AlreadyDone));
		Assert.False(_server.Holds("/in/a.csv"));
		Assert.Equal("new", _server.Text("/done/a.csv"));
	}

	[Fact]
	public async Task Move_WithTheSourceGoneAndTheDestinationThere_IsAlreadyDone()
	{
		FtpMoveResultV1 result = await MoveAsync("/in/gone.csv", "/done/old.csv").ConfigureAwait(true);

		Assert.True(result.AlreadyDone);
		Assert.Equal("old", _server.Text("/done/old.csv"));
	}

	[Fact]
	public async Task Move_OntoAFile_ReplacesItOnlyWithOverwrite()
	{
		_ = await Assert.ThrowsAsync<StepFailureException>(() => MoveAsync("/in/a.csv", "/done/old.csv")).ConfigureAwait(true);
		Assert.Equal("old", _server.Text("/done/old.csv"));

		_ = await MoveAsync("/in/a.csv", "/done/old.csv", overwrite: true).ConfigureAwait(true);

		Assert.Equal("new", _server.Text("/done/old.csv"));
		Assert.False(_server.Holds("/in/a.csv"));
	}

	[Theory]
	[InlineData("/in/gone.csv", "/done/gone.csv")]
	[InlineData("/in/sub", "/done/sub")]
	[InlineData("/in/sub/shortcut", "/done/shortcut")]
	[InlineData("/in/a.csv", "/done")]
	[InlineData("/", "/done/root")]
	[InlineData("/in/../keep/d.csv", "/done/d.csv")]
	public async Task Move_WhatCannotBeMoved_Fails(string source, string destination)
	{
		_ = await Assert.ThrowsAsync<StepFailureException>(() => MoveAsync(source, destination, overwrite: true)).ConfigureAwait(true);

		Assert.True(_server.Holds("/keep/d.csv"));
		Assert.True(_server.Holds("/in/sub/c.csv"));
	}

	[Fact]
	public async Task Delete_AFile_RemovesIt()
	{
		Assert.True((await DeleteAsync("/in/a.csv").ConfigureAwait(true)).Deleted);
		Assert.False(_server.Holds("/in/a.csv"));
	}

	[Fact]
	public async Task Delete_AMissingPath_SucceedsOnlyWhenThatIsIgnored()
	{
		Assert.False((await DeleteAsync("/in/gone.csv").ConfigureAwait(true)).Deleted);

		_ = await Assert.ThrowsAsync<StepFailureException>(() => DeleteAsync("/in/gone.csv", ignoreMissing: false)).ConfigureAwait(true);
	}

	[Theory]
	[InlineData("/in", false)]
	[InlineData("/", true)]
	[InlineData("/in/sub/..", true)]
	public async Task Delete_WhatIsRefused_RemovesNothing(string path, bool recursive)
	{
		_ = await Assert.ThrowsAsync<StepFailureException>(() => DeleteAsync(path, recursive)).ConfigureAwait(true);

		Assert.True(_server.Holds("/in/a.csv"));
		Assert.True(_server.Holds("/in/sub/c.csv"));
	}

	[Fact]
	public async Task Delete_Recursive_RemovesALinkAndNotWhatItLeadsTo()
	{
		Assert.True((await DeleteAsync("/in/sub", recursive: true).ConfigureAwait(true)).Deleted);

		Assert.False(_server.Holds("/in/sub"));
		Assert.True(_server.Holds("/keep/d.csv"));
	}

	[Fact]
	public async Task Delete_ATreeOverTheLimit_DeletesNothing()
	{
		_ = await Assert.ThrowsAsync<StepFailureException>(
			() => DeleteAsync("/in", recursive: true, options: static options => options.MaxDeleteEntries = 3)).ConfigureAwait(true);

		Assert.True(_server.Holds("/in/a.csv"));
		Assert.True(_server.Holds("/in/sub/c.csv"));
	}

	[Fact]
	public async Task CreateDirectory_CreatesTheMissingFoldersOnce()
	{
		Assert.True((await CreateAsync("/new/2026/03").ConfigureAwait(true)).Created);
		Assert.True(_server.Holds("/new/2026/03"));
		Assert.False((await CreateAsync("/new/2026/03").ConfigureAwait(true)).Created);
	}

	[Theory]
	[InlineData("/in/a.csv")]
	[InlineData("/in/a.csv/below")]
	[InlineData("/")]
	[InlineData("/in/./new")]
	public async Task CreateDirectory_WhatCannotBeCreated_Fails(string path)
	{
		_ = await Assert.ThrowsAsync<StepFailureException>(() => CreateAsync(path)).ConfigureAwait(true);
	}

	[Fact]
	public async Task Move_IntoAFolderThatIsNotThere_FailsAndKeepsTheSource()
	{
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => MoveAsync("/in/a.csv", "/nowhere/a.csv")).ConfigureAwait(true);

		Assert.Contains("does not exist", failure.Message, StringComparison.Ordinal);
		Assert.Equal("new", _server.Text("/in/a.csv"));
	}

	// Through the link, both paths name one file, which must not be renamed aside and removed as the file that is replaced
	[Fact]
	public async Task Move_ToTheSameFileThroughALink_IsAlreadyDone()
	{
		_ = _server.Link("/alias", "/in");

		FtpMoveResultV1 result = await MoveAsync("/in/a.csv", "/alias/a.csv", overwrite: true).ConfigureAwait(true);

		Assert.True(result.AlreadyDone);
		Assert.Equal("new", _server.Text("/in/a.csv"));
	}

	[Fact]
	public async Task Move_OntoANameThatDiffersInLetterCaseOnly_ReplacesNothing()
	{
		_ = _server.File("/in/A.csv", "other");

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => MoveAsync("/in/a.csv", "/in/A.csv", overwrite: true))
			.ConfigureAwait(true);

		Assert.Contains("letter case", failure.Message, StringComparison.Ordinal);
		Assert.Equal(("new", "other"), (_server.Text("/in/a.csv"), _server.Text("/in/A.csv")));
	}

	// Half a surrogate pair has no composed form to compare, which must not stop the move
	[Fact]
	public async Task Move_ANameThatIsNotWellFormedUnicode_ReplacesTheFile()
	{
		_ = _server.File("/in/half\ud800", "half");

		_ = await MoveAsync("/in/half\ud800", "/done/old.csv", overwrite: true).ConfigureAwait(true);

		Assert.Equal("half", _server.Text("/done/old.csv"));
	}

	[Fact]
	public async Task Move_WhenTheServerRefusesTheRename_PutsTheReplacedFileBack()
	{
		_server.RefusesRename = static (name, _) => name == "a.csv";

		_ = await Assert.ThrowsAsync<StepFailureException>(() => MoveAsync("/in/a.csv", "/done/old.csv", overwrite: true)).ConfigureAwait(true);

		Assert.Equal(("new", "old"), (_server.Text("/in/a.csv"), _server.Text("/done/old.csv")));
		Assert.DoesNotContain(_server.Paths, static path => path.Contains(".replaced-", StringComparison.Ordinal));
	}

	[Fact]
	public async Task Move_WhenTheReplacedFileCannotBePutBack_SaysWhereItIs()
	{
		_server.RefusesRename = static (name, _) => name == "a.csv" || name.StartsWith(".replaced-", StringComparison.Ordinal);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => MoveAsync("/in/a.csv", "/done/old.csv", overwrite: true))
			.ConfigureAwait(true);

		string aside = Assert.Single(_server.Paths, static path => path.Contains(".replaced-", StringComparison.Ordinal));
		Assert.Contains(aside[(aside.LastIndexOf('/') + 1)..], failure.Message, StringComparison.Ordinal);
		Assert.Equal("old", _server.Text(aside));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Move_CancelledWhileReplacing_SaysWhereTheFileIsOnlyWhenItCouldNotBePutBack(bool putBackRefused)
	{
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(Token);
		_server.RefusesRename = (name, _) =>
		{
			if (name == "a.csv")
			{
				caller.Cancel();
				return true;
			}

			return putBackRefused && name.StartsWith(".replaced-", StringComparison.Ordinal);
		};

		Task Step() => MoveAsync("/in/a.csv", "/done/old.csv", overwrite: true, caller.Token);

		if (putBackRefused)
		{
			StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(Step).ConfigureAwait(true);
			Assert.Contains(".replaced-", failure.Message, StringComparison.Ordinal);
		}
		else
		{
			_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(Step).ConfigureAwait(true);
			Assert.Equal("old", _server.Text("/done/old.csv"));
		}
	}

	[Fact]
	public async Task Delete_ATreeFromWhichAFolderGoesMeanwhile_Succeeds()
	{
		_server.Listed = folder =>
		{
			if (folder == "/in")
			{
				_server.Remove("/in/sub");
			}
		};

		Assert.True((await DeleteAsync("/in", recursive: true).ConfigureAwait(true)).Deleted);

		Assert.False(_server.Holds("/in"));
	}

	[Fact]
	public async Task Delete_AFolderThatGetsAFileMeanwhile_FailsAndKeepsTheFile()
	{
		_server.Listed = folder =>
		{
			if (folder == "/in/sub" && !_server.Holds("/in/sub/late.csv"))
			{
				_ = _server.File("/in/sub/late.csv", "late");
			}
		};

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => DeleteAsync("/in/sub", recursive: true)).ConfigureAwait(true);

		Assert.Contains("550", failure.Message, StringComparison.Ordinal);
		Assert.Equal("late", _server.Text("/in/sub/late.csv"));
	}

	[Fact]
	public async Task Delete_AFolderThatBecomesALinkAfterItWasRead_RemovesNothingBehindTheLink()
	{
		_ = _server.File("/keep/c.csv", "kept");
		_server.Listed = folder =>
		{
			if (folder == "/in/sub")
			{
				_ = _server.Link("/in/sub", "/keep");
			}
		};

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => DeleteAsync("/in/sub", recursive: true)).ConfigureAwait(true);

		Assert.Contains("changed", failure.Message, StringComparison.Ordinal);
		Assert.Equal("kept", _server.Text("/keep/c.csv"));
	}

	[Fact]
	public async Task Delete_ATreeWithMoreEntriesThanAreRead_DeletesNothing()
	{
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => DeleteAsync("/in", recursive: true, options: static options => options.MaxListVisitedEntries = 1)).ConfigureAwait(true);

		Assert.Contains("MaxListVisitedEntries", failure.Message, StringComparison.Ordinal);
		Assert.True(_server.Holds("/in/sub/c.csv"));
	}

	// The entries for the folder itself and its parent are not content, and above all nothing to delete
	[Fact]
	public async Task Delete_ATreeWhoseListingNamesDotEntries_PassesThemBy()
	{
		_server.AlsoListed.AddRange([new(".", IsDirectory: true, IsLink: false, 0, null), new("..", IsDirectory: true, IsLink: false, 0, null)]);

		Assert.True((await DeleteAsync("/in/sub", recursive: true).ConfigureAwait(true)).Deleted);

		Assert.True(_server.Holds("/in/a.csv"));
		Assert.False(_server.Holds("/in/sub"));
	}

	[Fact]
	public async Task Delete_ATreeWithAPathThatIsTooLong_DeletesNothing()
	{
		string deep = "/" + new string('d', 3_500);
		_ = _server.File($"{deep}/{new string('f', 1_000)}");

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => DeleteAsync(deep, recursive: true)).ConfigureAwait(true);

		Assert.Contains("longer than", failure.Message, StringComparison.Ordinal);
		Assert.Equal(2, _server.Paths.Count(path => path.StartsWith(deep, StringComparison.Ordinal)));
	}

	// Without MLST the folder is listed to find the entry, and that listing is bounded too
	[Fact]
	public async Task Delete_FromAFolderThatHoldsMoreThanIsSearched_IsRefused()
	{
		_server.Describes = false;

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => DeleteAsync("/in/a.csv", options: static options => options.MaxListVisitedEntries = 1)).ConfigureAwait(true);

		Assert.Contains("MaxListVisitedEntries", failure.Message, StringComparison.Ordinal);
		Assert.True(_server.Holds("/in/a.csv"));
	}

	[Fact]
	public async Task CreateDirectory_OverALinkThatLeadsNowhere_IsRefused()
	{
		_ = _server.Link("/in/dangling", "/gone");

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => CreateAsync("/in/dangling/new")).ConfigureAwait(true);

		Assert.Contains("link", failure.Message, StringComparison.Ordinal);
		Assert.False(_server.Holds("/gone"));
	}

	// Two runs of a step can race: the folder that the other one made is as good as one's own
	[Fact]
	public async Task CreateDirectory_WhenTheFolderAppearsMeanwhile_Succeeds()
	{
		_server.Creating = path => _server.Folder(path);

		FtpCreateDirectoryResultV1 result = await CreateAsync("/new").ConfigureAwait(true);

		Assert.False(result.Created);
		Assert.True(_server.Holds("/new"));
	}

	[Fact]
	public async Task CreateDirectory_WhenTheServerRefuses_FailsWithItsReply()
	{
		_server.Creating = path => _server.File(path);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => CreateAsync("/new")).ConfigureAwait(true);

		Assert.Contains("550", failure.Message, StringComparison.Ordinal);
	}

	private async Task<FtpMoveResultV1> MoveAsync(string source, string destination, bool overwrite = false, CancellationToken? cancellation = null)
	{
		using ServiceProvider provider = FtpStepsHost.Services(_server);
		return await provider.Steps().MoveV1Async(
			new FtpMoveRequestV1(FtpStepsHost.NAME, source, destination, overwrite), cancellationToken: cancellation ?? Token).ConfigureAwait(true);
	}

	private async Task<FtpDeleteResultV1> DeleteAsync(
		string path, bool recursive = false, bool ignoreMissing = true, Action<FtpStepOptions>? options = null)
	{
		using ServiceProvider provider = FtpStepsHost.Services(_server, options);
		return await provider.Steps().DeleteV1Async(
			new FtpDeleteRequestV1(FtpStepsHost.NAME, path, recursive, ignoreMissing), cancellationToken: Token).ConfigureAwait(true);
	}

	private async Task<FtpCreateDirectoryResultV1> CreateAsync(string path)
	{
		using ServiceProvider provider = FtpStepsHost.Services(_server);
		return await provider.Steps().CreateDirectoryV1Async(
			new FtpCreateDirectoryRequestV1(FtpStepsHost.NAME, path), cancellationToken: Token).ConfigureAwait(true);
	}
}
