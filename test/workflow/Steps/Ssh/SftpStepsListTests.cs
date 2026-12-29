// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Ssh.Internal;

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>
/// Tests of <c>Sftp/List</c> against a fake server: what it returns, how it walks folders, and that every bound holds while the server
/// is still sending, whatever the server says.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SftpStepsListTests : IDisposable
{
	// Far more than any limit of these tests, so that a step that reads everything before it bounds is caught by the count
	private const int MANY = 1_000_000;

	private readonly FakeSftpConnection _server = new();
	private readonly SshOptions _options = SftpStepsHost.Options();

	public SftpStepsListTests() => _server.Paths["in"] = FakeSftpConnection.Directory(".", "in");

	[Fact]
	public async Task ListV1Async_ReturnsFilesFoldersAndLinks_WithoutTheDotEntries()
	{
		_server.Folder = static folder =>
		[
			FakeSftpConnection.Directory(folder, "."),
			FakeSftpConnection.Directory(folder, ".."),
			FakeSftpConnection.Entry(folder, "a.csv", 12),
			FakeSftpConnection.Directory(folder, "old"),
			FakeSftpConnection.Entry(folder, "latest", 5, isLink: true),
		];

		SftpListResultV1 result = await ListAsync(new SftpListRequestV1("in")).ConfigureAwait(true);

		DateTimeOffset written = new(FakeSftpConnection.WRITTEN);
		Assert.Equal(
			[
				new SftpEntryV1("a.csv", "in/a.csv", IsDirectory: false, IsLink: false, 12, written),
				new SftpEntryV1("old", "in/old", IsDirectory: true, IsLink: false, 0, written),
				new SftpEntryV1("latest", "in/latest", IsDirectory: false, IsLink: true, 0, written),
			],
			result.Entries);
		Assert.False(result.Truncated);
		Assert.Equal(["in"], _server.Listed);
		Assert.True(_server.Disposed);
	}

	[Theory]
	[InlineData("in/", "in/a")]
	[InlineData("/", "/a")]
	[InlineData("in//", "in/a")]
	public async Task ListV1Async_JoinsTheFolderAndTheName_WithOneSlash(string folder, string expected)
	{
		_server.Paths[folder] = FakeSftpConnection.Directory(".", "x");
		_server.Folder = static listed => [FakeSftpConnection.Entry(listed, "a")];

		SftpListResultV1 result = await ListAsync(new SftpListRequestV1(folder)).ConfigureAwait(true);

		Assert.Equal(expected, Assert.Single(result.Entries).FullPath);
	}

	[Fact]
	public async Task ListV1Async_Pattern_MatchesNamesWithCase()
	{
		_server.Folder = static folder =>
		[
			FakeSftpConnection.Entry(folder, "a.csv"),
			FakeSftpConnection.Entry(folder, "b.CSV"),
			FakeSftpConnection.Entry(folder, "c.txt"),
		];

		SftpListResultV1 result = await ListAsync(new SftpListRequestV1("in", Pattern: "*.csv")).ConfigureAwait(true);

		Assert.Equal(["a.csv"], result.Entries.Select(static entry => entry.Name));
		Assert.False(result.Truncated);
	}

	[Fact]
	public async Task ListV1Async_Recursive_EntersFoldersButNoLink()
	{
		_server.Folder = static folder => folder switch
		{
			"in" => [FakeSftpConnection.Directory(folder, "sub"), FakeSftpConnection.Entry(folder, "out", isLink: true), FakeSftpConnection.Entry(folder, "both", isDirectory: true, isLink: true)],
			"in/sub" => [FakeSftpConnection.Entry(folder, "deep.txt", 3)],
			_ => throw new InvalidOperationException($"'{folder}' must not be listed."),
		};

		SftpListResultV1 result = await ListAsync(new SftpListRequestV1("in", Recursive: true)).ConfigureAwait(true);

		Assert.Equal(["in/sub", "in/out", "in/both", "in/sub/deep.txt"], result.Entries.Select(static entry => entry.FullPath));
		Assert.Equal(["in", "in/sub"], _server.Listed);
		Assert.False(result.Truncated);
	}

	[Fact]
	public async Task ListV1Async_NotRecursive_ListsOnlyTheFolder()
	{
		_server.Folder = static folder => [FakeSftpConnection.Directory(folder, "sub")];

		_ = await ListAsync(new SftpListRequestV1("in")).ConfigureAwait(true);

		Assert.Equal(["in"], _server.Listed);
	}

	// A server resolves links before it lists, so the entries of a folder that became a link are named below where the link leads
	[Fact]
	public async Task ListV1Async_Recursive_SubFolderThatBecameALink_IsLeftOutAndSaid()
	{
		_server.Folder = static folder => folder == "in"
			? [FakeSftpConnection.Directory(folder, "sub")]
			: [FakeSftpConnection.Entry("elsewhere", "passwd", 9), FakeSftpConnection.Entry("elsewhere", "shadow", 9)];

		SftpListResultV1 result = await ListAsync(new SftpListRequestV1("in", Recursive: true)).ConfigureAwait(true);

		Assert.Equal(["in/sub"], result.Entries.Select(static entry => entry.FullPath));
		Assert.True(result.Truncated);
		Assert.Equal(2, _server.Read);
	}

	[Fact]
	public async Task ListV1Async_Recursive_SubFolderThatIsGone_IsPassedOver()
	{
		_server.Folder = static folder => folder == "in"
			? [FakeSftpConnection.Directory(folder, "gone"), FakeSftpConnection.Entry(folder, "kept")]
			: throw new SftpPathNotFoundException("No such file");

		SftpListResultV1 result = await ListAsync(new SftpListRequestV1("in", Recursive: true)).ConfigureAwait(true);

		Assert.Equal(["in/gone", "in/kept"], result.Entries.Select(static entry => entry.FullPath));
		Assert.False(result.Truncated);
	}

	[Theory]
	[InlineData(3, null, 3)]
	[InlineData(3, 2, 2)]
	[InlineData(3, 50, 3)]
	public async Task ListV1Async_MoreEntriesThanTheLimit_StopsReadingAtTheLimit(int configured, int? requested, int returned)
	{
		_options.MaxListEntries = configured;
		_server.Folder = static folder => Enumerable.Range(0, MANY).Select(i => FakeSftpConnection.Entry(folder, $"f{i}"));

		SftpListResultV1 result = await ListAsync(new SftpListRequestV1("in", MaxEntries: requested)).ConfigureAwait(true);

		Assert.Equal(returned, result.Entries.Count);
		Assert.True(result.Truncated);
		Assert.Equal(returned + 1, _server.Read);
	}

	[Fact]
	public async Task ListV1Async_ExactlyTheLimit_IsNotTruncated()
	{
		_options.MaxListEntries = 2;
		_server.Folder = static folder => [FakeSftpConnection.Entry(folder, "a"), FakeSftpConnection.Entry(folder, "b")];

		SftpListResultV1 result = await ListAsync(new SftpListRequestV1("in")).ConfigureAwait(true);

		Assert.Equal(2, result.Entries.Count);
		Assert.False(result.Truncated);
	}

	// A server can send entries that match nothing, or the dot entries, without end
	[Theory]
	[InlineData("noise")]
	[InlineData(".")]
	[InlineData("..")]
	public async Task ListV1Async_MoreVisitedEntriesThanTheLimit_StopsReading(string name)
	{
		_options.MaxListVisitedEntries = 10;
		_server.Folder = folder => Enumerable.Repeat(FakeSftpConnection.Entry(folder, name), MANY);

		SftpListResultV1 result = await ListAsync(new SftpListRequestV1("in", Pattern: "*.csv")).ConfigureAwait(true);

		Assert.Empty(result.Entries);
		Assert.True(result.Truncated);
		Assert.Equal(11, _server.Read);
	}

	[Fact]
	public async Task ListV1Async_NameOfTheLongestLength_IsReturned()
	{
		string name = new('n', 1_024);
		_server.Folder = folder => [FakeSftpConnection.Entry(folder, name)];

		SftpListResultV1 result = await ListAsync(new SftpListRequestV1("in")).ConfigureAwait(true);

		Assert.Equal(name, Assert.Single(result.Entries).Name);
	}

	[Theory]
	[InlineData(1_025, "longer than 1024 characters")]
	[InlineData(0, "no name")]
	public async Task ListV1Async_UnusableName_FailsAtOnce(int length, string reason)
		=> await AssertNameRefusedAsync(new string('n', length), reason).ConfigureAwait(true);

	// A name never holds a slash: one that did would name a place other than an entry of the folder
	[Theory]
	[InlineData("a/b")]
	[InlineData("../../escape")]
	public async Task ListV1Async_NameWithASlash_FailsAtOnce(string name)
		=> await AssertNameRefusedAsync(name, "holds a slash").ConfigureAwait(true);

	// No file system holds a null character in a name, and code behind a later step may cut a path short at one
	[Theory]
	[InlineData("a\0b")]
	[InlineData("\0")]
	public async Task ListV1Async_NameWithANullCharacter_FailsAtOnce(string name)
		=> await AssertNameRefusedAsync(name, "holds a null character").ConfigureAwait(true);

	// SSH.NET takes the name after the last slash, so a name the server sent with one shows as an entry from below the folder
	[Theory]
	[InlineData("../../x")]
	[InlineData("/etc/x")]
	[InlineData("below/x")]
	public async Task ListV1Async_EntryNamedBelowTheFolder_Fails(string sent)
	{
		_server.Folder = folder => [FakeSftpConnection.Entry(folder, "x") with { FullName = $"{FakeSftpConnection.Canonical(folder)}/{sent}" }];

		StepFailureException failure = await Assert
			.ThrowsAsync<StepFailureException>(() => ListAsync(new SftpListRequestV1("in")))
			.ConfigureAwait(true);

		Assert.Equal("The server returned a name that holds a slash.", failure.Message);
	}

	private async Task AssertNameRefusedAsync(string name, string reason)
	{
		_server.Folder = folder => Enumerable.Repeat(FakeSftpConnection.Entry(folder, name), MANY);

		StepFailureException failure = await Assert
			.ThrowsAsync<StepFailureException>(() => ListAsync(new SftpListRequestV1("in", Pattern: "x")))
			.ConfigureAwait(true);

		Assert.Contains(reason, failure.Message, StringComparison.Ordinal);
		Assert.True(failure.Message.Length < 200);
		Assert.Equal(1, _server.Read);
	}

	// A server that shows a folder inside every folder would otherwise grow the paths without end
	[Fact]
	public async Task ListV1Async_Recursive_PathLongerThanTheLimit_Fails()
	{
		string name = new('d', 1_000);
		_server.Folder = folder => [FakeSftpConnection.Directory(folder, name)];

		StepFailureException failure = await Assert
			.ThrowsAsync<StepFailureException>(() => ListAsync(new SftpListRequestV1("in", Recursive: true)))
			.ConfigureAwait(true);

		Assert.Contains("longer than 4096 characters", failure.Message, StringComparison.Ordinal);
		Assert.Equal(5, _server.Read);
	}

	[Theory]
	[InlineData(false, "does not exist")]
	[InlineData(true, "is not a folder")]
	public async Task ListV1Async_NoFolder_Fails(bool isFile, string reason)
	{
		if (isFile)
		{
			_server.Paths["file"] = FakeSftpConnection.Entry(".", "file", 1);
		}

		StepFailureException failure = await Assert
			.ThrowsAsync<StepFailureException>(() => ListAsync(new SftpListRequestV1("file")))
			.ConfigureAwait(true);

		Assert.Contains(reason, failure.Message, StringComparison.Ordinal);
		Assert.Empty(_server.Listed);
		Assert.True(_server.Disposed);
	}

	[Theory]
	[InlineData(0, null, "MaxEntries")]
	[InlineData(-1, null, "MaxEntries")]
	[InlineData(null, 1_025, "Pattern")]
	public async Task ListV1Async_UnusableRequest_FailsBeforeConnecting(int? maxEntries, int? patternLength, string reason)
	{
		SftpListRequestV1 request = new("in", patternLength is { } length ? new string('*', length) : null, MaxEntries: maxEntries);
		SftpSteps steps = SftpStepsHost.NeverConnects(_options);

		StepFailureException failure = await Assert
			.ThrowsAsync<StepFailureException>(() => steps.ListV1Async(request, TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		Assert.Contains(reason, failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ListV1Async_RemotePathTooLong_FailsBeforeConnecting()
	{
		SftpSteps steps = SftpStepsHost.NeverConnects(_options);

		StepFailureException failure = await Assert
			.ThrowsAsync<StepFailureException>(() => steps.ListV1Async(new SftpListRequestV1(new string('p', 4_097)), TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		Assert.Contains("longer than 4096 characters", failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("")]
	[InlineData("  ")]
	public async Task ListV1Async_BlankRemotePath_Throws(string path)
	{
		SftpSteps steps = SftpStepsHost.NeverConnects(_options);

		_ = await Assert
			.ThrowsAsync<ArgumentException>(() => steps.ListV1Async(new SftpListRequestV1(path), TestContext.Current.CancellationToken))
			.ConfigureAwait(true);
	}

	[Fact]
	public async Task ListV1Async_Cancelled_IsNotAStepFailure()
	{
		using CancellationTokenSource abort = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		_server.Folder = folder => Enumerable.Range(0, MANY).Select(i =>
		{
			abort.Cancel();
			return FakeSftpConnection.Entry(folder, $"f{i}");
		});

		_ = await Assert
			.ThrowsAnyAsync<OperationCanceledException>(() => SftpStepsHost.Over(_options, _server).ListV1Async(new SftpListRequestV1("in"), abort.Token))
			.ConfigureAwait(true);
		Assert.True(_server.Disposed);
	}

	public void Dispose() => _server.Dispose();

	private Task<SftpListResultV1> ListAsync(SftpListRequestV1 request)
		=> SftpStepsHost.Over(_options, _server).ListV1Async(request, TestContext.Current.CancellationToken);
}
