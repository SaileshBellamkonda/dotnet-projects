// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>
/// Tests of <c>Sftp/Move</c> against a fake server with links: a second run, what is at the destination, links at either end, and that
/// a move that fails or is refused loses no file.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SftpStepsMoveTests : IDisposable
{
	private readonly FakeSftpTree _server = new();
	private readonly SshOptions _options = SftpStepsHost.Options();

	public SftpStepsMoveTests()
		=> _server
			.File("/srv/in/a.csv", "new")
			.File("/srv/done/old.csv", "old")
			.File("/srv/outside/keep.txt", "keep")
			.Folder("/srv/done/folder")
			.Link("/srv/in/link", "../outside/keep.txt")
			.Link("/srv/done/link", "../outside/keep.txt")
			.Link("/srv/done/broken", "no-folder/nothing")
			.Link("/srv/same", "in");

	[Fact]
	public async Task MoveV1Async_File_MovesAndSaysSoTheSecondTime()
	{
		SftpMoveRequestV1 request = new("in/a.csv", "done/a.csv");

		SftpMoveResultV1 first = await MoveAsync(request).ConfigureAwait(true);
		SftpMoveResultV1 second = await MoveAsync(request).ConfigureAwait(true);

		Assert.Equal(("done/a.csv", false), (first.Destination, first.AlreadyDone));
		Assert.True(second.AlreadyDone);
		Assert.False(_server.Has("/srv/in/a.csv"));
		Assert.Equal("new", _server.Content("/srv/done/a.csv"));
		Assert.Equal(["rename /srv/in/a.csv /srv/done/a.csv"], _server.Changes);
	}

	[Theory]
	[InlineData("in/missing", "done/a.csv")]
	[InlineData("in/missing", "done/folder")]
	[InlineData("in/missing", "done/link")]
	[InlineData("missing/a.csv", "missing/b.csv")]
	public async Task MoveV1Async_SourceGoneAndNoFileAtTheDestination_Fails(string source, string destination)
	{
		StepFailureException failure = await FailAsync(new SftpMoveRequestV1(source, destination)).ConfigureAwait(true);

		Assert.Contains("does not exist", failure.Message, StringComparison.Ordinal);
		Assert.Empty(_server.Changes);
	}

	[Theory]
	[InlineData("in/link", "is a link")]
	[InlineData("same", "is a link")]
	[InlineData("done/broken", "is a link")]
	[InlineData("done/folder", "is a folder")]
	public async Task MoveV1Async_SourceThatIsNoFile_IsRefused(string source, string reason)
	{
		StepFailureException failure = await FailAsync(new SftpMoveRequestV1(source, "done/moved", Overwrite: true)).ConfigureAwait(true);

		Assert.Contains(reason, failure.Message, StringComparison.Ordinal);
		Assert.Empty(_server.Changes);
		Assert.Equal("keep", _server.Content("/srv/outside/keep.txt"));
	}

	[Theory]
	[InlineData("done/old.csv")]
	[InlineData("done/link")]
	[InlineData("done/broken")]
	public async Task MoveV1Async_SomethingAtTheDestination_FailsWithoutOverwrite(string destination)
	{
		StepFailureException failure = await FailAsync(new SftpMoveRequestV1("in/a.csv", destination)).ConfigureAwait(true);

		Assert.Contains("already exists", failure.Message, StringComparison.Ordinal);
		Assert.Empty(_server.Changes);
	}

	[Fact]
	public async Task MoveV1Async_Overwrite_ReplacesAFile()
	{
		SftpMoveResultV1 result = await MoveAsync(new SftpMoveRequestV1("in/a.csv", "done/old.csv", Overwrite: true)).ConfigureAwait(true);

		Assert.False(result.AlreadyDone);
		Assert.Equal("new", _server.Content("/srv/done/old.csv"));
		AssertNothingLeftAside();
	}

	[Theory]
	[InlineData("/srv/done/link")]
	[InlineData("/srv/done/broken")]
	public async Task MoveV1Async_Overwrite_ReplacesALinkAndNotItsTarget(string destination)
	{
		_ = await MoveAsync(new SftpMoveRequestV1("in/a.csv", destination, Overwrite: true)).ConfigureAwait(true);

		Assert.Equal("new", _server.Content(destination));
		Assert.Equal("keep", _server.Content("/srv/outside/keep.txt"));
		AssertNothingLeftAside();
	}

	[Fact]
	public async Task MoveV1Async_FolderAtTheDestination_FailsAlsoWithOverwrite()
	{
		StepFailureException failure = await FailAsync(new SftpMoveRequestV1("in/a.csv", "done/folder", Overwrite: true)).ConfigureAwait(true);

		Assert.Contains("is a folder", failure.Message, StringComparison.Ordinal);
		Assert.Empty(_server.Changes);
	}

	[Theory]
	[InlineData("in/a.csv")]
	[InlineData("/srv/in/a.csv")]
	[InlineData("same/a.csv")]
	public async Task MoveV1Async_BothPathsNameOneFile_ChangesNothing(string destination)
	{
		SftpMoveResultV1 result = await MoveAsync(new SftpMoveRequestV1("in/a.csv", destination, Overwrite: true)).ConfigureAwait(true);

		Assert.True(result.AlreadyDone);
		Assert.Empty(_server.Changes);
		Assert.Equal("new", _server.Content("/srv/in/a.csv"));
	}

	// Where letter case or Unicode form does not tell names apart, the destination could be the source itself
	[Theory]
	[InlineData("/srv/in/a.csv", "/srv/In/a.csv")]
	[InlineData("/srv/in/caf\u00E9", "/srv/in/cafe\u0301")]
	public async Task MoveV1Async_Overwrite_PathsThatDifferOnlyInCaseOrForm_IsRefused(string source, string destination)
	{
		_ = _server.File(source, "one").File(destination, "two");

		StepFailureException failure = await FailAsync(new SftpMoveRequestV1(source, destination, Overwrite: true)).ConfigureAwait(true);

		Assert.Contains("only in letter case", failure.Message, StringComparison.Ordinal);
		Assert.Empty(_server.Changes);
	}

	[Fact]
	public async Task MoveV1Async_DestinationFolderMissing_Fails()
	{
		StepFailureException failure = await FailAsync(new SftpMoveRequestV1("in/a.csv", "missing/a.csv")).ConfigureAwait(true);

		Assert.Contains("folder of the destination", failure.Message, StringComparison.Ordinal);
		Assert.Empty(_server.Changes);
	}

	// As across two file systems: the old file was already set aside when the rename of the source is refused
	[Fact]
	public async Task MoveV1Async_Overwrite_RenameRefused_LeavesTheDestinationAsItWas()
	{
		int renames = 0;
		_server.Before = (operation, _) =>
		{
			if (operation == "rename" && ++renames == 2)
			{
				throw new SshException("Failure");
			}
		};

		StepFailureException failure = await FailAsync(new SftpMoveRequestV1("in/a.csv", "done/old.csv", Overwrite: true)).ConfigureAwait(true);

		Assert.Equal("Failure", failure.Message);
		Assert.Equal("new", _server.Content("/srv/in/a.csv"));
		Assert.Equal("old", _server.Content("/srv/done/old.csv"));
		AssertNothingLeftAside();
	}

	// The connection is gone, so the old file cannot be put back: the failure has to say where it is
	[Fact]
	public async Task MoveV1Async_Overwrite_OldFileCannotBePutBack_SaysWhereItIs()
	{
		int renames = 0;
		_server.Before = (operation, _) =>
		{
			if (operation == "rename" && ++renames >= 2)
			{
				throw new SshConnectionException("Connection lost");
			}
		};

		StepFailureException failure = await FailAsync(new SftpMoveRequestV1("in/a.csv", "done/old.csv", Overwrite: true)).ConfigureAwait(true);

		string aside = _server.Changes[0].Split('/')[^1];
		Assert.StartsWith(".replaced-", aside, StringComparison.Ordinal);
		Assert.Contains(aside, failure.Message, StringComparison.Ordinal);
		Assert.Contains("could not be put back", failure.Message, StringComparison.Ordinal);
		Assert.Equal("old", _server.Content($"/srv/done/{aside}"));
		Assert.Equal("new", _server.Content("/srv/in/a.csv"));
	}

	[Fact]
	public async Task MoveV1Async_Overwrite_CancelledHalfway_PutsTheOldFileBack()
	{
		using CancellationTokenSource abort = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		int renames = 0;
		_server.Before = (operation, _) =>
		{
			if (operation == "rename" && ++renames == 1)
			{
				abort.Cancel();
			}
		};

		_ = await Assert
			.ThrowsAnyAsync<OperationCanceledException>(() => SftpStepsHost.Over(_options, _server)
				.MoveV1Async(new SftpMoveRequestV1("in/a.csv", "done/old.csv", Overwrite: true), abort.Token))
			.ConfigureAwait(true);

		Assert.Equal("new", _server.Content("/srv/in/a.csv"));
		Assert.Equal("old", _server.Content("/srv/done/old.csv"));
		AssertNothingLeftAside();
	}

	// The source turns into a link after it was checked: the rename takes the link, never what it leads to
	[Fact]
	public async Task MoveV1Async_SourceSwappedForALinkBeforeTheRename_MovesTheLink()
	{
		_server.Before = (operation, _) =>
		{
			if (operation == "rename")
			{
				_server.Link("/srv/in/a.csv", "/srv/outside/keep.txt");
			}
		};

		_ = await MoveAsync(new SftpMoveRequestV1("in/a.csv", "done/a.csv")).ConfigureAwait(true);

		Assert.Equal("/srv/outside/keep.txt", _server.Target("/srv/done/a.csv"));
		Assert.Equal("keep", _server.Content("/srv/outside/keep.txt"));
	}

	[Theory]
	[InlineData("/", "done/a.csv")]
	[InlineData("in/a.csv", "/")]
	[InlineData("in/..", "done/a.csv")]
	[InlineData("in/a.csv", "..")]
	[InlineData("in/a.csv", "done/./a.csv")]
	[InlineData("in/a.csv", "done/a\0.csv")]
	public async Task MoveV1Async_PathThatCouldReachElsewhere_FailsBeforeConnecting(string source, string destination)
		=> _ = await Assert
			.ThrowsAsync<StepFailureException>(() => SftpStepsHost.NeverConnects(_options)
				.MoveV1Async(new SftpMoveRequestV1(source, destination, Overwrite: true), TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

	[Theory]
	[InlineData("", "b")]
	[InlineData("a", " ")]
	public async Task MoveV1Async_BlankPath_Throws(string source, string destination)
		=> _ = await Assert
			.ThrowsAsync<ArgumentException>(() => SftpStepsHost.NeverConnects(_options)
				.MoveV1Async(new SftpMoveRequestV1(source, destination), TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

	public void Dispose() => _server.Dispose();

	private void AssertNothingLeftAside()
		=> Assert.DoesNotContain(
			_server.Changes.Where(static change => change.Contains(".replaced-", StringComparison.Ordinal)).Select(static change => change.Split(' ')[^1]),
			path => path.Contains(".replaced-", StringComparison.Ordinal) && _server.Has(path));

	private Task<SftpMoveResultV1> MoveAsync(SftpMoveRequestV1 request)
		=> SftpStepsHost.Over(_options, _server).MoveV1Async(request, TestContext.Current.CancellationToken);

	private Task<StepFailureException> FailAsync(SftpMoveRequestV1 request)
		=> Assert.ThrowsAsync<StepFailureException>(() => MoveAsync(request));
}
