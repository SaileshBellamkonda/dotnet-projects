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

	private async Task<FtpMoveResultV1> MoveAsync(string source, string destination, bool overwrite = false)
	{
		using ServiceProvider provider = FtpStepsHost.Services(_server);
		return await provider.Steps().MoveV1Async(
			new FtpMoveRequestV1(FtpStepsHost.NAME, source, destination, overwrite), cancellationToken: Token).ConfigureAwait(true);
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
