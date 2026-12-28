// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary><c>Ftp/List</c> and <c>Ftp/Exists</c>, with the bounds and the link rules of the SFTP steps.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FtpStepsBrowseTests
{
	private readonly FakeFtpConnection _server = new FakeFtpConnection()
		.File("/in/a.csv", "12")
		.File("/in/b.txt")
		.File("/in/sub/c.csv")
		.Link("/in/shortcut", "/elsewhere")
		.File("/elsewhere/d.csv");

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public async Task List_AFolder_ReturnsItsEntries()
	{
		FtpListResultV1 result = await ListAsync(new FtpListRequestV1(FtpStepsHost.NAME, "/in")).ConfigureAwait(true);

		Assert.Equal(["a.csv", "b.txt", "shortcut", "sub"], result.Entries.Select(static entry => entry.Name).Order(StringComparer.Ordinal));
		FtpEntryV1 file = Assert.Single(result.Entries, static entry => entry.Name == "a.csv");
		Assert.Equal(("/in/a.csv", 2L, false, false), (file.FullPath, file.Size, file.IsDirectory, file.IsLink));
		Assert.Equal(new DateTimeOffset(FakeFtpConnection.WRITTEN), file.ModifiedAt);
		FtpEntryV1 link = Assert.Single(result.Entries, static entry => entry.IsLink);
		Assert.Equal(0, link.Size);
		Assert.False(result.Truncated);
	}

	[Fact]
	public async Task List_Recursive_EntersFoldersAndNoLinks()
	{
		FtpListResultV1 result = await ListAsync(new FtpListRequestV1(FtpStepsHost.NAME, "/in", "*.csv", Recursive: true)).ConfigureAwait(true);

		Assert.Equal(["/in/a.csv", "/in/sub/c.csv"], result.Entries.Select(static entry => entry.FullPath).Order(StringComparer.Ordinal));
	}

	[Theory]
	[InlineData(2, 1_000, 100_000)]
	[InlineData(null, 2, 100_000)]
	[InlineData(50, 2, 100_000)]
	[InlineData(null, 1_000, 2)]
	public async Task List_PastABound_SaysThatItIsTruncated(int? asked, int most, int visited)
	{
		FtpListResultV1 result = await ListAsync(new FtpListRequestV1(FtpStepsHost.NAME, "/in", MaxEntries: asked), options =>
		{
			options.MaxListEntries = most;
			options.MaxListVisitedEntries = visited;
		}).ConfigureAwait(true);

		Assert.Equal(2, result.Entries.Count);
		Assert.True(result.Truncated);
	}

	[Theory]
	[InlineData("/in/a.csv", null)]
	[InlineData("/nowhere", null)]
	[InlineData("/in", 0)]
	public async Task List_WhatCannotBeListed_Fails(string path, int? most)
	{
		_ = await Assert.ThrowsAsync<StepFailureException>(
			() => ListAsync(new FtpListRequestV1(FtpStepsHost.NAME, path, MaxEntries: most))).ConfigureAwait(true);
	}

	[Theory]
	[InlineData("/in/a.csv", true, false, 2)]
	[InlineData("/in/sub", true, true, 0)]
	[InlineData("/in/missing", false, false, 0)]
	public async Task Exists_SaysWhatThePathLeadsTo(string path, bool exists, bool folder, long size)
	{
		using ServiceProvider provider = FtpStepsHost.Services(_server);

		FtpExistsResultV1 result = await provider.Steps().ExistsV1Async(
			new FtpExistsRequestV1(FtpStepsHost.NAME, path), cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal((exists, folder, size), (result.Exists, result.IsDirectory, result.Size));
		Assert.Equal(exists, result.ModifiedAt is not null);
	}

	[Fact]
	public async Task List_WithAPatternThatIsTooLong_FailsBeforeConnecting()
	{
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => ListAsync(new FtpListRequestV1(FtpStepsHost.NAME, "/in", new string('*', 1_025)))).ConfigureAwait(true);

		Assert.Contains("Pattern", failure.Message, StringComparison.Ordinal);
		Assert.Empty(_server.SignIns);
	}

	// What lies behind the link is not listed, and only a folder that is still there counts as left out
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task List_Recursive_WithAFolderThatChangesMeanwhile_DoesNotEnterIt(bool becomesALink)
	{
		_server.Listed = folder =>
		{
			if (folder != "/in")
			{
				return;
			}

			_server.Remove("/in/sub");
			if (becomesALink)
			{
				_ = _server.Link("/in/sub", "/elsewhere");
			}
		};

		FtpListResultV1 result = await ListAsync(new FtpListRequestV1(FtpStepsHost.NAME, "/in", Recursive: true)).ConfigureAwait(true);

		Assert.DoesNotContain(result.Entries, static entry => entry.Name is "c.csv" or "d.csv");
		Assert.Equal(becomesALink, result.Truncated);
	}

	[Fact]
	public async Task List_WithDotEntries_LeavesThemOut()
	{
		_server.AlsoListed.AddRange([new(".", IsDirectory: true, IsLink: false, 0, null), new("..", IsDirectory: true, IsLink: false, 0, null)]);

		FtpListResultV1 result = await ListAsync(new FtpListRequestV1(FtpStepsHost.NAME, "/elsewhere", Recursive: true)).ConfigureAwait(true);

		Assert.Equal("d.csv", Assert.Single(result.Entries).Name);
	}

	[Theory]
	[InlineData(0, "no name")]
	[InlineData(1_025, "longer than 1024")]
	public async Task List_WithANameThatNoFileSystemHas_Fails(int length, string reason)
	{
		_server.AlsoListed.Add(new(new string('n', length), IsDirectory: false, IsLink: false, 1, null));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => ListAsync(new FtpListRequestV1(FtpStepsHost.NAME, "/in"))).ConfigureAwait(true);

		Assert.Contains(reason, failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task List_WithAPathThatIsTooLong_Fails()
	{
		string deep = "/" + new string('d', 3_500);
		_ = _server.File($"{deep}/{new string('f', 1_000)}");

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => ListAsync(new FtpListRequestV1(FtpStepsHost.NAME, deep))).ConfigureAwait(true);

		Assert.Contains("path longer than", failure.Message, StringComparison.Ordinal);
	}

	private async Task<FtpListResultV1> ListAsync(FtpListRequestV1 request, Action<FtpStepOptions>? options = null)
	{
		using ServiceProvider provider = FtpStepsHost.Services(_server, options);
		return await provider.Steps().ListV1Async(request, cancellationToken: Token).ConfigureAwait(true);
	}
}
