// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Ssh.Internal;

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>
/// <c>Sftp/Move</c>, <c>Sftp/Delete</c> and <c>Sftp/CreateDirectory</c> against a real OpenSSH server: that no link's target is removed,
/// moved or replaced, and what the server does when the tree changes under a step.
/// </summary>
/// <remarks>Each test works in a folder of its own, with links that lead to files beside what it changes.</remarks>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SftpStepsServerChangeTests(SftpServerFixture server) : IClassFixture<SftpServerFixture>
{
	private const string TREE = """
		mkdir -p $d/outside/deep $d/in/sub/empty $d/done &&
		printf keep > $d/outside/keep.txt && printf deep > $d/outside/deep/keep.txt &&
		printf new > $d/in/a.csv && printf b > $d/in/sub/b.csv && printf old > $d/done/old.csv &&
		ln -s ../outside/keep.txt $d/in/to-file &&
		ln -s ../../outside $d/in/sub/to-folder &&
		ln -s no-folder/nothing $d/in/sub/broken &&
		ln -s circle $d/in/sub/circle &&
		ln -s ../outside/keep.txt $d/done/link &&
		ln -s outside $d/shortcut &&
		chown -R sftp change
		""";

	// What the links lead to, which every test expects to find as it was unless it says otherwise
	private const string OUTSIDE = "keep deep";

	private readonly string _folder = $"change/{Guid.NewGuid():N}";

	[Theory]
	[InlineData("in/to-file")]
	[InlineData("in/sub/to-folder")]
	[InlineData("in/sub/broken")]
	[InlineData("in/sub/circle")]
	[InlineData("shortcut")]
	public async Task DeleteV1Async_Link_RemovesTheLinkOnly(string path)
	{
		await ArrangeAsync().ConfigureAwait(true);

		SftpDeleteResultV1 result = await DeleteAsync(path, recursive: true).ConfigureAwait(true);

		Assert.True(result.Deleted);
		Assert.Equal("gone", await RunAsync($"test -L {_folder}/{path} && echo there || echo gone").ConfigureAwait(true));
		Assert.Equal(OUTSIDE, await OutsideAsync().ConfigureAwait(true));
	}

	[Fact]
	public async Task DeleteV1Async_Recursive_RemovesTheTreeAndNoTargetOfALinkInIt()
	{
		await ArrangeAsync().ConfigureAwait(true);

		SftpDeleteResultV1 first = await DeleteAsync("in", recursive: true).ConfigureAwait(true);
		SftpDeleteResultV1 second = await DeleteAsync("in", recursive: true).ConfigureAwait(true);

		Assert.True(first.Deleted);
		Assert.False(second.Deleted);
		Assert.Equal("done outside shortcut", await ListAsync(string.Empty).ConfigureAwait(true));
		Assert.Equal(OUTSIDE, await OutsideAsync().ConfigureAwait(true));
	}

	[Theory]
	[InlineData("shortcut/keep.txt", false, "outside", "deep")]
	[InlineData("shortcut/deep", true, "outside", "keep.txt")]
	public async Task DeleteV1Async_PathInsideALinkedFolder_DeletesInTheFolderItLeadsTo(string path, bool recursive, string folder, string left)
	{
		await ArrangeAsync().ConfigureAwait(true);

		SftpDeleteResultV1 result = await DeleteAsync(path, recursive).ConfigureAwait(true);

		Assert.True(result.Deleted);
		Assert.Equal(left, await ListAsync(folder).ConfigureAwait(true));
		Assert.Contains("shortcut", await ListAsync(string.Empty).ConfigureAwait(true), StringComparison.Ordinal);
	}

	[Fact]
	public async Task DeleteV1Async_OverTheLimitOrNotRecursive_DeletesNothing()
	{
		await ArrangeAsync().ConfigureAwait(true);
		SshOptions options = server.RequireOptions();
		options.MaxDeleteEntries = 3;
		string before = await RunAsync($"find {_folder} | sort").ConfigureAwait(true);

		StepFailureException over = await Assert
			.ThrowsAsync<StepFailureException>(() => new SftpSteps(options, logger: null, meterFactory: null)
				.DeleteV1Async(new SftpDeleteRequestV1($"{_folder}/in", Recursive: true), TestContext.Current.CancellationToken))
			.ConfigureAwait(true);
		StepFailureException full = await Assert
			.ThrowsAsync<StepFailureException>(() => DeleteAsync("in", recursive: false))
			.ConfigureAwait(true);

		Assert.Contains("nothing was deleted", over.Message, StringComparison.Ordinal);
		Assert.Contains("not empty", full.Message, StringComparison.Ordinal);
		Assert.Equal(before, await RunAsync($"find {_folder} | sort").ConfigureAwait(true));
	}

	[Fact]
	public async Task DeleteV1Async_EmptyFolderAndMissingPaths()
	{
		await ArrangeAsync().ConfigureAwait(true);

		Assert.True((await DeleteAsync("in/sub/empty", recursive: false).ConfigureAwait(true)).Deleted);
		Assert.False((await DeleteAsync("in/sub/empty", recursive: false).ConfigureAwait(true)).Deleted);
		Assert.False((await DeleteAsync("missing/below", recursive: true).ConfigureAwait(true)).Deleted);
		Assert.False((await DeleteAsync("in/a.csv/below", recursive: true).ConfigureAwait(true)).Deleted);
		Assert.False((await DeleteAsync("in/sub/broken/below", recursive: true).ConfigureAwait(true)).Deleted);
	}

	// The check right before each removal, with a folder really swapped on the server after the tree was read
	[Fact]
	public async Task DeleteV1Async_FolderSwappedForALinkBeforeItIsEmptied_RemovesNothingBehindTheLink()
	{
		await ArrangeAsync().ConfigureAwait(true);
		await RunAsync($"mkdir {_folder}/victim && printf victim > {_folder}/victim/b.csv && mkdir {_folder}/victim/empty && chown -R sftp change").ConfigureAwait(true);
		int looked = 0;
		SftpSteps steps = Hooked(async (operation, path) =>
		{
			// The second look at the folder "sub" is the check before its first removal; the first is the listing of the tree
			if (operation == "find" && path.EndsWith("/in/sub", StringComparison.Ordinal) && ++looked == 1)
			{
				await RunAsync($"rm -r {_folder}/in/sub && ln -s ../victim {_folder}/in/sub").ConfigureAwait(false);
			}
		});

		StepFailureException failure = await Assert
			.ThrowsAsync<StepFailureException>(() => steps.DeleteV1Async(
				new SftpDeleteRequestV1($"{_folder}/in", Recursive: true), TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		Assert.Contains("changed while the step ran", failure.Message, StringComparison.Ordinal);
		Assert.Equal("b.csv empty", await ListAsync("victim").ConfigureAwait(true));
	}

	// What the library sends for a listed entry, when the name it was listed under has become something else
	[Fact]
	public async Task Connection_EntrySwappedAfterItWasListed_ActsOnTheNameAndNotOnTheTarget()
	{
		await ArrangeAsync().ConfigureAwait(true);
		using SshConnectionContext context = SshConnectionFactory.Create(server.RequireOptions(), overrides: null, logger: null);
		using ISftpConnection connection = await OpenAsync(context, TestContext.Current.CancellationToken).ConfigureAwait(true);
		Dictionary<string, SftpRemoteEntry> listed = await EntriesAsync(connection, $"{_folder}/in").ConfigureAwait(true);
		string folder = listed["a.csv"].FullName[..^"/a.csv".Length];

		// A file that is now a link: removed as the link, then renamed as the link
		await RunAsync($"ln -sfn ../outside/keep.txt {_folder}/in/a.csv").ConfigureAwait(true);
		await connection.RenameAsync(listed["a.csv"], $"{folder}/moved", TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal("../outside/keep.txt", await RunAsync($"readlink {_folder}/in/moved").ConfigureAwait(true));
		SftpRemoteEntry moved = (await EntriesAsync(connection, folder).ConfigureAwait(true))["moved"];
		await connection.DeleteAsync(moved, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// A folder that is now a link to a folder: the server removes no folder through a link
		await RunAsync($"mkdir {_folder}/outside/hollow && chown sftp {_folder}/outside/hollow && rm -r {_folder}/in/sub && ln -s ../outside/hollow {_folder}/in/sub")
			.ConfigureAwait(true);
		_ = await Assert
			.ThrowsAnyAsync<SshException>(() => connection.DeleteAsync(listed["sub"], TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		Assert.Equal("deep hollow keep.txt", await ListAsync("outside").ConfigureAwait(true));
		Assert.Equal(OUTSIDE, await OutsideAsync().ConfigureAwait(true));
	}

	// The window that stays: a folder above an entry, swapped after the check, is followed. SFTP has no way to hold a folder open
	[Fact]
	public async Task Connection_FolderAboveAListedEntrySwapped_IsFollowed()
	{
		await ArrangeAsync().ConfigureAwait(true);
		using SshConnectionContext context = SshConnectionFactory.Create(server.RequireOptions(), overrides: null, logger: null);
		using ISftpConnection connection = await OpenAsync(context, TestContext.Current.CancellationToken).ConfigureAwait(true);
		SftpRemoteEntry entry = (await EntriesAsync(connection, $"{_folder}/in/sub").ConfigureAwait(true))["b.csv"];

		await RunAsync($"printf other > {_folder}/outside/b.csv && chown sftp {_folder}/outside/b.csv && rm -r {_folder}/in/sub && ln -s ../outside {_folder}/in/sub")
			.ConfigureAwait(true);
		await connection.DeleteAsync(entry, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal("deep keep.txt", await ListAsync("outside").ConfigureAwait(true));
	}

	[Fact]
	public async Task MoveV1Async_File_MovesAndSaysSoTheSecondTime()
	{
		await ArrangeAsync().ConfigureAwait(true);

		SftpMoveResultV1 first = await MoveAsync("in/a.csv", "done/a.csv").ConfigureAwait(true);
		SftpMoveResultV1 second = await MoveAsync("in/a.csv", "done/a.csv").ConfigureAwait(true);

		Assert.False(first.AlreadyDone);
		Assert.True(second.AlreadyDone);
		Assert.Equal("new", await RunAsync($"cat {_folder}/done/a.csv").ConfigureAwait(true));
	}

	[Theory]
	[InlineData("in/to-file", "is a link")]
	[InlineData("in/sub/to-folder", "is a link")]
	[InlineData("shortcut", "is a link")]
	[InlineData("in/sub", "is a folder")]
	public async Task MoveV1Async_SourceThatIsNoFile_IsRefused(string source, string reason)
	{
		await ArrangeAsync().ConfigureAwait(true);
		string before = await RunAsync($"find {_folder} | sort").ConfigureAwait(true);

		StepFailureException failure = await Assert
			.ThrowsAsync<StepFailureException>(() => MoveAsync(source, "done/moved", overwrite: true))
			.ConfigureAwait(true);

		Assert.Contains(reason, failure.Message, StringComparison.Ordinal);
		Assert.Equal(before, await RunAsync($"find {_folder} | sort").ConfigureAwait(true));
	}

	[Theory]
	[InlineData("done/old.csv")]
	[InlineData("done/link")]
	public async Task MoveV1Async_SomethingAtTheDestination_NeedsOverwrite_AndNoTargetOfALinkChanges(string destination)
	{
		await ArrangeAsync().ConfigureAwait(true);

		StepFailureException refused = await Assert
			.ThrowsAsync<StepFailureException>(() => MoveAsync("in/a.csv", destination))
			.ConfigureAwait(true);
		SftpMoveResultV1 replaced = await MoveAsync("in/a.csv", destination, overwrite: true).ConfigureAwait(true);

		Assert.Contains("already exists", refused.Message, StringComparison.Ordinal);
		Assert.False(replaced.AlreadyDone);
		Assert.Equal("new regular file", await RunAsync($"echo $(cat {_folder}/{destination}) $(stat -c %F {_folder}/{destination})").ConfigureAwait(true));
		Assert.Equal("link old.csv", await ListAsync("done").ConfigureAwait(true));
		Assert.Equal(OUTSIDE, await OutsideAsync().ConfigureAwait(true));
	}

	[Fact]
	public async Task MoveV1Async_SameFileThroughALinkedFolder_ChangesNothing()
	{
		await ArrangeAsync().ConfigureAwait(true);

		SftpMoveResultV1 result = await MoveAsync("outside/keep.txt", "shortcut/keep.txt", overwrite: true).ConfigureAwait(true);

		Assert.True(result.AlreadyDone);
		Assert.Equal(OUTSIDE, await OutsideAsync().ConfigureAwait(true));
	}

	// The source cannot leave its folder, after the old file was already set aside
	[Fact]
	public async Task MoveV1Async_RenameRefused_LeavesTheDestinationAsItWas()
	{
		await ArrangeAsync().ConfigureAwait(true);
		await RunAsync($"mkdir {_folder}/locked && printf new > {_folder}/locked/a.csv && chown sftp {_folder}/locked/a.csv && chown root {_folder}/locked && chmod 755 {_folder}/locked")
			.ConfigureAwait(true);

		_ = await Assert
			.ThrowsAsync<StepFailureException>(() => MoveAsync("locked/a.csv", "done/old.csv", overwrite: true))
			.ConfigureAwait(true);

		Assert.Equal("old new", await RunAsync($"echo $(cat {_folder}/done/old.csv) $(cat {_folder}/locked/a.csv)").ConfigureAwait(true));
		Assert.Equal("link old.csv", await ListAsync("done").ConfigureAwait(true));
	}

	[Fact]
	public async Task CreateDirectoryV1Async_CreatesWhatIsMissing_AndSaysSoTheSecondTime()
	{
		await ArrangeAsync().ConfigureAwait(true);

		SftpCreateDirectoryResultV1 first = await CreateAsync("in/2026/03").ConfigureAwait(true);
		SftpCreateDirectoryResultV1 second = await CreateAsync("in/2026/03").ConfigureAwait(true);
		SftpCreateDirectoryResultV1 behindALink = await CreateAsync("shortcut").ConfigureAwait(true);

		Assert.Equal((true, false, false), (first.Created, second.Created, behindALink.Created));
		Assert.Equal("directory", await RunAsync($"stat -c %F {_folder}/in/2026/03").ConfigureAwait(true));
	}

	[Theory]
	[InlineData("in/sub/broken")]
	[InlineData("in/sub/circle")]
	[InlineData("in/a.csv/below")]
	[InlineData("in/a.csv")]
	public async Task CreateDirectoryV1Async_SomethingInTheWay_FailsAndCreatesNothing(string path)
	{
		await ArrangeAsync().ConfigureAwait(true);
		await RunAsync($"mkdir {_folder}/in/sub/no-folder && chown sftp {_folder}/in/sub/no-folder").ConfigureAwait(true);
		string before = await RunAsync($"find {_folder} | sort").ConfigureAwait(true);

		_ = await Assert.ThrowsAsync<StepFailureException>(() => CreateAsync(path)).ConfigureAwait(true);

		Assert.Equal(before, await RunAsync($"find {_folder} | sort").ConfigureAwait(true));
	}

	// A name on its own lies in the folder a session starts in
	[Fact]
	public async Task ChangeSteps_WorkInTheStartFolder()
	{
		string name = Guid.NewGuid().ToString("N");
		SftpSteps steps = Steps();
		CancellationToken token = TestContext.Current.CancellationToken;

		Assert.True((await steps.CreateDirectoryV1Async(new SftpCreateDirectoryRequestV1(name), token).ConfigureAwait(true)).Created);
		Assert.True((await steps.DeleteV1Async(new SftpDeleteRequestV1(name), token).ConfigureAwait(true)).Deleted);
	}

	private Task<string> ArrangeAsync() => RunAsync($"d={_folder}; {TREE}");

	private Task<string> RunAsync(string script) => server.RunAsync(script, TestContext.Current.CancellationToken);

	// The names in a folder of the test, on one line
	private Task<string> ListAsync(string folder) => RunAsync($"echo $(ls -A {_folder}/{folder} | sort)");

	private Task<string> OutsideAsync() => RunAsync($"echo $(cat {_folder}/outside/keep.txt {_folder}/outside/deep/keep.txt | sed 's/keepdeep/keep deep/')");

	private SftpSteps Steps() => new(server.RequireOptions(), logger: null, meterFactory: null);

	private Task<SftpDeleteResultV1> DeleteAsync(string path, bool recursive)
		=> Steps().DeleteV1Async(new SftpDeleteRequestV1($"{_folder}/{path}", recursive), TestContext.Current.CancellationToken);

	private Task<SftpMoveResultV1> MoveAsync(string source, string destination, bool overwrite = false)
		=> Steps().MoveV1Async(new SftpMoveRequestV1($"{_folder}/{source}", $"{_folder}/{destination}", overwrite), TestContext.Current.CancellationToken);

	private Task<SftpCreateDirectoryResultV1> CreateAsync(string path)
		=> Steps().CreateDirectoryV1Async(new SftpCreateDirectoryRequestV1($"{_folder}/{path}"), TestContext.Current.CancellationToken);

	// Steps over a real connection, with a script run before an operation of it
	private SftpSteps Hooked(Func<string, string, Task> before)
		=> new(server.RequireOptions(), logger: null, meterFactory: null,
			async (context, token) => new HookedConnection(await OpenAsync(context, token).ConfigureAwait(false), before));

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The connection owns the client and disposes it.")]
	private static async Task<ISftpConnection> OpenAsync(SshConnectionContext context, CancellationToken cancellationToken)
	{
		SftpClient client = new(context.ConnectionInfo);
		client.HostKeyReceived += context.OnHostKeyReceived;
		await client.ConnectAsync(cancellationToken).ConfigureAwait(false);
		return new SftpClientConnection(client);
	}

	private static async Task<Dictionary<string, SftpRemoteEntry>> EntriesAsync(ISftpConnection connection, string folder)
	{
		Dictionary<string, SftpRemoteEntry> entries = new(StringComparer.Ordinal);
		await foreach (SftpRemoteEntry entry in connection.ListAsync(folder, TestContext.Current.CancellationToken).ConfigureAwait(false))
		{
			entries[entry.Name] = entry;
		}

		return entries;
	}

	private sealed class HookedConnection(ISftpConnection inner, Func<string, string, Task> before) : ISftpConnection
	{
		private int _listed;

		public async Task<SftpRemoteEntry?> FindAsync(string path, CancellationToken cancellationToken)
		{
			// Only once the tree has been read, which is after the folder "sub" was listed
			if (_listed > 0)
			{
				await before("find", path).ConfigureAwait(false);
			}

			return await inner.FindAsync(path, cancellationToken).ConfigureAwait(false);
		}

		public IAsyncEnumerable<SftpRemoteEntry> ListAsync(string path, CancellationToken cancellationToken)
		{
			if (path.EndsWith("/in/sub", StringComparison.Ordinal))
			{
				_listed++;
			}

			return inner.ListAsync(path, cancellationToken);
		}

		public Task DeleteAsync(SftpRemoteEntry listed, CancellationToken cancellationToken) => inner.DeleteAsync(listed, cancellationToken);

		public Task RenameAsync(SftpRemoteEntry listed, string destination, CancellationToken cancellationToken)
			=> inner.RenameAsync(listed, destination, cancellationToken);

		public Task CreateDirectoryAsync(string path, CancellationToken cancellationToken) => inner.CreateDirectoryAsync(path, cancellationToken);

		public void Dispose() => inner.Dispose();
	}
}
