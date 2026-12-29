// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.Versioning;

namespace GoldBull.NetTiller.Management.Archive;

// Links below the root. The store rewrites the configuration of its repository and removes lock files, so a link that leads to another place would make it
// do that there.
public sealed partial class GitConfigArchiveStoreTests
{
	[Fact]
	[UnsupportedOSPlatform("windows")]
	public async Task Store_OverARepositoryThatIsALink_RefusesEveryCallAndChangesNothingThere()
	{
		// Arrange: another repository with a setting of its own, where the repository of the store is expected.
		Assert.SkipWhen(OperatingSystem.IsWindows(), "Creating a link needs a right that a test run may not have.");
		ConfigArchiveAddResult added = await _sandbox.CreateStore().AddAsync(GitStoreSandbox.Entry(), Ct);
		string other = Path.Combine(_sandbox.Folder, "other.git");
		Directory.Move(_sandbox.Repository, other);
		await File.AppendAllTextAsync(Path.Combine(other, "config"), "[remote \"origin\"]\n\turl = /nowhere\n", Ct);
		await File.WriteAllTextAsync(Path.Combine(other, "commondir"), ".\n", Ct);
		_ = Directory.CreateSymbolicLink(_sandbox.Repository, other);
		SortedDictionary<string, string> before = GitStoreSandbox.Snapshot(other);
		GitConfigArchiveStore store = _sandbox.CreateStore();

		// Act and Assert
		_ = await Assert.ThrowsAsync<InvalidDataException>(() => store.GetLatestAsync("cmdb-100", ConfigSource.Running, Ct));
		_ = await Assert.ThrowsAsync<InvalidDataException>(() => store.GetAsync(added.VersionId, Ct));
		_ = await Assert.ThrowsAsync<InvalidDataException>(() => store.ListAsync("cmdb-100", ConfigSource.Running, 10, Ct));
		_ = await Assert.ThrowsAsync<InvalidDataException>(() => store.ListDevicesAsync(Ct));
		_ = await Assert.ThrowsAsync<InvalidDataException>(() => store.AddAsync(GitStoreSandbox.Entry(hash: 'b'), Ct));
		Assert.Equal(before, GitStoreSandbox.Snapshot(other));
	}

	[Theory]
	[InlineData("refs")]
	[InlineData("refs/heads")]
	[InlineData("objects")]
	[UnsupportedOSPlatform("windows")]
	public async Task AddAsync_OverALinkedDirectoryOfTheRepository_IsRefusedAndRemovesNothingThere(string directory)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(directory);
		Assert.SkipWhen(OperatingSystem.IsWindows(), "Creating a link needs a right that a test run may not have.");
		_ = await _sandbox.CreateStore().AddAsync(GitStoreSandbox.Entry(), Ct);
		string path = Path.Combine(_sandbox.Repository, directory);
		string other = Path.Combine(_sandbox.Folder, "other");
		Directory.Move(path, other);
		await File.WriteAllBytesAsync(Path.Combine(other, "keep.lock"), [], Ct);
		_ = Directory.CreateSymbolicLink(path, other);
		SortedDictionary<string, string> before = GitStoreSandbox.Snapshot(other);
		GitConfigArchiveStore store = _sandbox.CreateStore();

		// Act and Assert
		_ = await Assert.ThrowsAsync<InvalidDataException>(() => store.AddAsync(GitStoreSandbox.Entry(hash: 'b'), Ct));
		Assert.Equal(before, GitStoreSandbox.Snapshot(other));
	}

	// The lock files that a killed write left are looked for below refs, and the search stays below it.
	[Fact]
	[UnsupportedOSPlatform("windows")]
	public async Task AddAsync_WithALinkBelowTheReferences_RemovesNoLockFileBehindIt()
	{
		// Arrange
		Assert.SkipWhen(OperatingSystem.IsWindows(), "Creating a link needs a right that a test run may not have.");
		_ = await _sandbox.CreateStore().AddAsync(GitStoreSandbox.Entry(), Ct);
		string other = Path.Combine(_sandbox.Folder, "other");
		_ = Directory.CreateDirectory(other);
		string kept = Path.Combine(other, "keep.lock");
		await File.WriteAllBytesAsync(kept, [], Ct);
		_ = Directory.CreateSymbolicLink(Path.Combine(_sandbox.Repository, "refs", "linked"), other);

		// Act
		ConfigArchiveAddResult added = await _sandbox.CreateStore().AddAsync(GitStoreSandbox.Entry(hash: 'b'), Ct);

		// Assert
		Assert.Equal(ConfigArchiveAddStatus.Added, added.Status);
		Assert.True(File.Exists(kept), "A lock file outside the repository was removed.");
	}

	// Only another writer is worth waiting for. A lock file that cannot be opened for any other reason stays so, and the call has to say that. A link that leads
	// to itself stands for such a reason, as a read only or failing file system does.
	[Fact]
	[UnsupportedOSPlatform("windows")]
	public async Task AddAsync_WhenTheLockFileCannotBeOpened_FailsInsteadOfWaiting()
	{
		// Arrange
		Assert.SkipWhen(OperatingSystem.IsWindows(), "Creating a link needs a right that a test run may not have.");
		_ = await _sandbox.CreateStore().AddAsync(GitStoreSandbox.Entry(), Ct);
		string path = Path.Combine(_sandbox.Root, GitConfigArchiveStore.LOCK_FILE);
		File.Delete(path);
		_ = File.CreateSymbolicLink(path, path);
		GitConfigArchiveStore store = _sandbox.CreateStore();
		using CancellationTokenSource giveUp = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		giveUp.CancelAfter(_patience);

		// Act and Assert
		_ = await Assert.ThrowsAsync<IOException>(() => store.AddAsync(GitStoreSandbox.Entry(hash: 'b'), giveUp.Token));
	}
}
