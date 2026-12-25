// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Text;

namespace GoldBull.NetTiller.Management.Archive;

// Writing a version, the lock that keeps writers apart and the repair of what a killed writer left.
public sealed partial class GitConfigArchiveStore
{
	private static readonly TimeSpan _lockRetry = TimeSpan.FromMilliseconds(50);

	// Lock files are looked for below the references, and a link does not take the search out of them.
	private static readonly EnumerationOptions _belowReferences = new() { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };

	// The writers of this process wait here instead of polling the lock file. One per root, kept for the life of the process.
	private static readonly ConcurrentDictionary<string, SemaphoreSlim> _writers = new(StringComparer.Ordinal);

	// The whole configuration of the repository. Any other one is replaced, so that no setting planted there reaches git.
	private static readonly byte[] _repositoryConfig =
		"[core]\n\trepositoryformatversion = 0\n\tfilemode = false\n\tbare = true\n\tlogallrefupdates = false\n"u8.ToArray();

	private int _warnedOfBroadRoot;

	[LoggerMessage(
		EventId = ArchiveLogBlock.BROAD_ROOT,
		Level = LogLevel.Warning,
		EventName = "ArchiveRootNotPrivate",
		Message = "The directory of the configuration archive is open to more than its owner. Restrict it to its owner.")]
	private static partial void LogBroadRoot(ILogger logger);

	private async Task<ConfigArchiveAddResult> WriteAsync(ConfigArchiveEntry entry, CancellationToken cancellationToken)
	{
		SemaphoreSlim writer = _writers.GetOrAdd(RootDirectory, static _ => new SemaphoreSlim(1, 1));
		await writer.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			CreateRoot();
			using FileStream held = await LockAsync(cancellationToken).ConfigureAwait(false);
			GitProcess git = CreateGit();
			await RepairAsync(git, cancellationToken).ConfigureAwait(false);
			return await CommitAsync(git, entry, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			_ = writer.Release();
		}
	}

	private void CreateRoot()
	{
		if (OperatingSystem.IsWindows())
		{
			_ = Directory.CreateDirectory(RootDirectory);
		}
		else if (!Directory.Exists(RootDirectory))
		{
			_ = Directory.CreateDirectory(RootDirectory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
		}
		else
		{
			const UnixFileMode OTHERS = UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute
				| UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;
			if ((File.GetUnixFileMode(RootDirectory) & OTHERS) != 0 && Interlocked.Exchange(ref _warnedOfBroadRoot, 1) == 0)
			{
				LogBroadRoot(Logger);
			}
		}

		_ = Directory.CreateDirectory(Path.Combine(RootDirectory, HOME_DIRECTORY));
	}

	// The system frees the file when its holder dies, so a lock never outlives a process.
	private async Task<FileStream> LockAsync(CancellationToken cancellationToken)
	{
		string path = Path.Combine(RootDirectory, LOCK_FILE);
		while (true)
		{
			try
			{
				return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
			}
			catch (IOException exception) when (IsHeld(exception))
			{
				// Nothing completes the task, so the wait ends at its limit or with the token.
				await new TaskCompletionSource().Task.WaitAsync(_lockRetry, TimeProvider.System, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
				cancellationToken.ThrowIfCancellationRequested();
			}
		}
	}

	// Only another writer is waited for, as any other failure would stay. A sharing or lock violation on Windows, EWOULDBLOCK elsewhere.
	private static bool IsHeld(IOException exception) => OperatingSystem.IsWindows()
		? exception.HResult is unchecked((int)0x80070020) or unchecked((int)0x80070021)
		: exception.HResult == (OperatingSystem.IsMacOS() || OperatingSystem.IsFreeBSD() ? 35 : 11);

	// The store writes, replaces and removes files in these directories, so none of them may lead elsewhere.
	private void RefuseLinks()
	{
		string repository = Repository;
		foreach (string directory in (ReadOnlySpan<string>)[repository, Path.Combine(repository, "objects"), Path.Combine(repository, "refs"), Path.Combine(repository, "refs", "heads")])
		{
			if (new DirectoryInfo(directory).LinkTarget is not null)
			{
				throw new InvalidDataException("The repository of the configuration archive is or holds a link, which the store does not follow.");
			}
		}
	}

	// Only the holder of the lock runs this, so every lock file and the index are left over from a writer that was killed.
	private async Task RepairAsync(GitProcess git, CancellationToken cancellationToken)
	{
		RefuseLinks();
		string repository = Repository;
		File.Delete(Path.Combine(RootDirectory, INDEX_FILE));
		File.Delete(Path.Combine(RootDirectory, INDEX_FILE + ".lock"));
		_ = Directory.CreateDirectory(repository);

		foreach (string file in Directory.GetFiles(repository, "*.lock"))
		{
			File.Delete(file);
		}

		string references = Path.Combine(repository, "refs");
		if (Directory.Exists(references))
		{
			foreach (string file in Directory.GetFiles(references, "*.lock", _belowReferences))
			{
				File.Delete(file);
			}
		}

		OwnRepository();
		if (!File.Exists(Path.Combine(repository, "HEAD")) || !Directory.Exists(Path.Combine(repository, "objects")) || !Directory.Exists(references))
		{
			_ = await git.RunAsync(["init", "--quiet", "--bare", "--template=", "--initial-branch=main"], cancellationToken: cancellationToken).ConfigureAwait(false);
			OwnRepository();
		}
	}

	// git always reads the configuration of the repository it works on, and follows "commondir" to another one. Both are put right before git runs.
	private void OwnRepository()
	{
		string repository = Repository;
		File.Delete(Path.Combine(repository, "commondir"));
		File.Delete(Path.Combine(repository, "config.worktree"));

		string config = Path.Combine(repository, "config");
		if (File.Exists(config) && File.ReadAllBytes(config).AsSpan().SequenceEqual(_repositoryConfig))
		{
			return;
		}

		// Moved into place, so that a reader never sees a part of it.
		string fresh = config + "." + Path.GetRandomFileName();
		File.WriteAllBytes(fresh, _repositoryConfig);
		File.Move(fresh, config, overwrite: true);
	}

	// Plumbing only: none of these commands reads a work tree, and the settings of the process turn off the hooks of the ones that have any.
	private static async Task<ConfigArchiveAddResult> CommitAsync(GitProcess git, ConfigArchiveEntry entry, CancellationToken cancellationToken)
	{
		string directory = GitArchiveFiles.DeviceDirectory(entry.DeviceKey);
		string? head = await ReadHeadAsync(git, cancellationToken).ConfigureAwait(false);
		if (head is not null)
		{
			string[] commits = await ReadCommitsAsync(git, head, directory, entry.Source, 1, cancellationToken).ConfigureAwait(false);
			if (commits.Length > 0)
			{
				ConfigArchiveEntry latest = (await ReadEntriesAsync(git, commits, directory, entry.Source, cancellationToken).ConfigureAwait(false))[0].Entry;
				if (string.Equals(latest.Sha256, entry.Sha256, StringComparison.Ordinal) && string.Equals(latest.Text, entry.Text, StringComparison.Ordinal))
				{
					return new ConfigArchiveAddResult { Status = ConfigArchiveAddStatus.Unchanged, VersionId = commits[0] };
				}
			}

			_ = await git.RunAsync(["read-tree", head], cancellationToken: cancellationToken).ConfigureAwait(false);
		}

		string text = await WriteBlobAsync(git, _strictUtf8.GetBytes(entry.Text), cancellationToken).ConfigureAwait(false);
		string metadata = await WriteBlobAsync(git, GitArchiveFiles.WriteMetadata(entry), cancellationToken).ConfigureAwait(false);
		_ = await git.RunAsync(
			[
				"update-index",
				"--add",
				"--cacheinfo",
				"100644," + text + "," + GitArchiveFiles.TextPath(directory, entry.Source),
				"--cacheinfo",
				"100644," + metadata + "," + GitArchiveFiles.MetadataPath(directory, entry.Source),
			],
			cancellationToken: cancellationToken).ConfigureAwait(false);
		string tree = (await git.RunAsync(["write-tree"], cancellationToken: cancellationToken).ConfigureAwait(false)).Text;

		// The message is fixed, so nothing of a device is in a commit but its files.
		string[] parent = head is null ? [] : ["-p", head];
		string commit = (await git.RunAsync(["commit-tree", tree, .. parent, "-m", "Add a configuration version"], cancellationToken: cancellationToken)
			.ConfigureAwait(false)).Text;

		// With the old value, so that the branch never loses a commit that was put there in between.
		_ = await git.RunAsync(["update-ref", "--no-deref", BRANCH, commit, head ?? new string('0', COMMIT_ID_LENGTH)], cancellationToken: cancellationToken)
			.ConfigureAwait(false);

		return new ConfigArchiveAddResult { Status = ConfigArchiveAddStatus.Added, VersionId = commit };
	}

	private static async Task<string> WriteBlobAsync(GitProcess git, byte[] content, CancellationToken cancellationToken) =>
		(await git.RunAsync(["hash-object", "-w", "--no-filters", "--stdin"], content, cancellationToken: cancellationToken).ConfigureAwait(false)).Text;
}
