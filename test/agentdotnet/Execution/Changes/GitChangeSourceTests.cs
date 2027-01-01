// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Changes;

/// <summary>
/// Tests for <see cref="GitChangeSource"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GitChangeSourceTests
{
	private const string CONTENT = "line one\nline two\nline three\nline four\nline five\n";

	[Theory]
	[InlineData("sha1")]
	[InlineData("sha256")]
	public async Task ReadAsync_WorkTreeChanges_ReportsEachFileOnce(string objectFormat)
	{
		using TemporaryRepository repository = await TemporaryRepository.CreateAsync(objectFormat);
		repository.WriteFile(CONTENT, "modified.txt");
		repository.WriteFile(CONTENT + "a", "staged.txt");
		repository.WriteFile(CONTENT + "b", "deleted.txt");
		repository.WriteFile(CONTENT + "c", "old name.txt");
		repository.WriteFile(CONTENT, "unchanged.txt");
		await repository.CommitAllAsync();
		repository.WriteFile("changed", "modified.txt");
		repository.WriteFile("changed", "staged.txt");
		await repository.GitAsync("add", "staged.txt");
		repository.WriteFile("changed again", "staged.txt");
		File.Delete(repository.FullPath("deleted.txt"));
		await repository.GitAsync("mv", "old name.txt", "new name.txt");
		repository.WriteFile("new", "sub folder", "untracked file.txt");
		repository.WriteFile("new", "added.txt");
		await repository.GitAsync("add", "added.txt");

		GitChangeResult result = await new GitChangeSource().ReadAsync(repository.Root, cancellationToken: TestContext.Current.CancellationToken);

		Assert.Null(result.Failure);
		Assert.Equal(repository.Root, Path.TrimEndingDirectorySeparator(result.WorkTreeRoot!));
		Assert.Equal(
			[
				new ChangedFile(repository.FullPath("added.txt"), ChangeKind.Added),
				new ChangedFile(repository.FullPath("deleted.txt"), ChangeKind.Deleted),
				new ChangedFile(repository.FullPath("modified.txt"), ChangeKind.Modified),
				new ChangedFile(repository.FullPath("new name.txt"), ChangeKind.Renamed, repository.FullPath("old name.txt")),
				new ChangedFile(repository.FullPath("staged.txt"), ChangeKind.Modified),
				new ChangedFile(repository.FullPath("sub folder", "untracked file.txt"), ChangeKind.Untracked),
			],
			result.Files);
	}

	[Theory]
	[InlineData("sha1")]
	[InlineData("sha256")]
	public async Task ReadAsync_BaseRef_AddsCommittedChanges(string objectFormat)
	{
		using TemporaryRepository repository = await TemporaryRepository.CreateAsync(objectFormat);
		repository.WriteFile(CONTENT, "kept.txt");
		repository.WriteFile(CONTENT + "a", "old.txt");
		repository.WriteFile(CONTENT + "b", "gone.txt");
		await repository.CommitAllAsync();
		await repository.GitAsync("tag", "start");
		repository.WriteFile("changed", "kept.txt");
		await repository.GitAsync("mv", "old.txt", "new.txt");
		await repository.GitAsync("rm", "--quiet", "gone.txt");
		repository.WriteFile("new", "committed.txt");
		await repository.CommitAllAsync();
		repository.WriteFile("changed twice", "kept.txt");
		repository.WriteFile("new", "untracked.txt");

		GitChangeResult result = await new GitChangeSource().ReadAsync(repository.Root, "start", TestContext.Current.CancellationToken);

		Assert.Null(result.Failure);
		Assert.Equal(
			[
				new ChangedFile(repository.FullPath("committed.txt"), ChangeKind.Added),
				new ChangedFile(repository.FullPath("gone.txt"), ChangeKind.Deleted),
				new ChangedFile(repository.FullPath("kept.txt"), ChangeKind.Modified),
				new ChangedFile(repository.FullPath("new.txt"), ChangeKind.Renamed, repository.FullPath("old.txt")),
				new ChangedFile(repository.FullPath("untracked.txt"), ChangeKind.Untracked),
			],
			result.Files);
	}

	[Fact]
	public async Task ReadAsync_FromASubFolder_ReportsTheWholeWorkTree()
	{
		using TemporaryRepository repository = await TemporaryRepository.CreateAsync();
		repository.WriteFile("new", "top.txt");
		repository.WriteFile("new", "sub", "inner.txt");

		GitChangeResult result = await new GitChangeSource().ReadAsync(repository.FullPath("sub"), cancellationToken: TestContext.Current.CancellationToken);

		Assert.Equal([repository.FullPath("sub", "inner.txt"), repository.FullPath("top.txt")], result.Files.Select(static file => file.Path));
	}

	[Fact]
	public async Task ReadAsync_RemovedFromTheIndexOnly_IsReportedOnceAsUntracked()
	{
		using TemporaryRepository repository = await TemporaryRepository.CreateAsync();
		repository.WriteFile(CONTENT, "file.txt");
		await repository.CommitAllAsync();
		await repository.GitAsync("rm", "--quiet", "--cached", "file.txt");

		GitChangeResult result = await new GitChangeSource().ReadAsync(repository.Root, cancellationToken: TestContext.Current.CancellationToken);

		Assert.Equal([new ChangedFile(repository.FullPath("file.txt"), ChangeKind.Untracked)], result.Files);
	}

	[Fact]
	public async Task ReadAsync_CleanWorkTree_SucceedsWithoutFiles()
	{
		using TemporaryRepository repository = await TemporaryRepository.CreateAsync();
		repository.WriteFile(CONTENT, "file.txt");
		await repository.CommitAllAsync();

		GitChangeResult result = await new GitChangeSource().ReadAsync(repository.Root, cancellationToken: TestContext.Current.CancellationToken);

		Assert.True(result.Succeeded);
		Assert.Empty(result.Files);
	}

	[Theory]
	[InlineData("--output=written.txt")]
	[InlineData("-p")]
	[InlineData(" ")]
	[InlineData("no-such-ref")]
	public async Task ReadAsync_UnusableBaseRef_CouldNotRun(string baseRef)
	{
		using TemporaryRepository repository = await TemporaryRepository.CreateAsync();
		repository.WriteFile(CONTENT, "file.txt");
		await repository.CommitAllAsync();

		GitChangeResult result = await new GitChangeSource().ReadAsync(repository.Root, baseRef, TestContext.Current.CancellationToken);

		Assert.False(result.Succeeded);
		Assert.NotEmpty(result.Failure!);
		Assert.Empty(result.Files);
		Assert.False(File.Exists(repository.FullPath("written.txt")));
	}

	[Fact]
	public async Task ReadAsync_NoRepository_CouldNotRun()
	{
		DirectoryInfo folder = Directory.CreateTempSubdirectory("agentdotnet-nogit-");
		try
		{
			GitChangeResult result = await new GitChangeSource().ReadAsync(folder.FullName, cancellationToken: TestContext.Current.CancellationToken);

			Assert.False(result.Succeeded);
			Assert.NotEmpty(result.Failure!);
		}
		finally
		{
			folder.Delete(true);
		}
	}

	[Fact]
	public async Task ReadAsync_NoGit_CouldNotRun()
	{
		GitChangeSource source = new("agentdotnet-no-such-program");

		GitChangeResult result = await source.ReadAsync(Path.GetTempPath(), cancellationToken: TestContext.Current.CancellationToken);

		Assert.False(result.Succeeded);
		Assert.Contains("agentdotnet-no-such-program", result.Failure, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ReadAsync_NoFolder_CouldNotRun()
	{
		string missing = Path.Join(Path.GetTempPath(), "agentdotnet-missing-" + Guid.NewGuid().ToString("N"));

		GitChangeResult result = await new GitChangeSource().ReadAsync(missing, cancellationToken: TestContext.Current.CancellationToken);

		Assert.False(result.Succeeded);
	}
}
