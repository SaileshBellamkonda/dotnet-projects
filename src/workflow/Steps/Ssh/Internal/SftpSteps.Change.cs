// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh.Internal;

// The steps that change the server. An entry is removed or renamed only as its folder lists it, because that is the one way SSH.NET
// acts on a link itself and not on what it leads to.
internal sealed partial class SftpSteps
{
	// What a file replaced by a move is renamed to until the source has taken its place
	private const string REPLACED_PREFIX = ".replaced-";

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when a path of the request is <see langword="null"/> or whitespace.</exception>
	/// <exception cref="OperationCanceledException">Thrown, unwrapped, when <paramref name="cancellationToken"/> is canceled.</exception>
	public Task<SftpMoveResultV1> MoveV1Async(SftpMoveRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		RemoteName source = Split(request.Source);
		RemoteName destination = Split(request.Destination);

		return ExecuteAsync(
			request.Connection,
			context => OnConnectionAsync(context, server => MoveAsync(server, request, source, destination, cancellationToken), cancellationToken),
			_move, cancellationToken);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <c>request.RemotePath</c> is <see langword="null"/> or whitespace.</exception>
	/// <exception cref="OperationCanceledException">Thrown, unwrapped, when <paramref name="cancellationToken"/> is canceled.</exception>
	public Task<SftpDeleteResultV1> DeleteV1Async(SftpDeleteRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		RemoteName target = Split(request.RemotePath);

		return ExecuteAsync(
			request.Connection,
			context => OnConnectionAsync(context, server => DeleteAsync(server, request, target, cancellationToken), cancellationToken),
			_delete, cancellationToken);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <c>request.RemotePath</c> is <see langword="null"/> or whitespace.</exception>
	/// <exception cref="OperationCanceledException">Thrown, unwrapped, when <paramref name="cancellationToken"/> is canceled.</exception>
	public Task<SftpCreateDirectoryResultV1> CreateDirectoryV1Async(SftpCreateDirectoryRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		RemoteName target = Split(request.RemotePath);

		return ExecuteAsync(
			request.Connection,
			context => OnConnectionAsync(context, server => CreateDirectoryAsync(server, target, cancellationToken), cancellationToken),
			_createDirectory, cancellationToken);
	}

	/// <summary>Splits a path into the folder and the name, refusing one that could mean something else than its own last part.</summary>
	/// <param name="path">The path of the request.</param>
	/// <returns>The folder, <c>.</c> for a name on its own, and the name.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="path"/> is <see langword="null"/> or whitespace.</exception>
	/// <exception cref="StepFailureException">Thrown when the path is too long, is the root, or holds <c>.</c>, <c>..</c> or a null character.</exception>
	private static RemoteName Split(string path)
	{
		RequireRemotePath(path);
		string trimmed = path.TrimEnd('/');

		// A backslash separates names on a Windows server, so it counts here too
		string? fault = trimmed.Length == 0
			? "is the root"
			: trimmed.Contains('\0', StringComparison.Ordinal)
				? "holds a null character"
				: trimmed.Split('/', '\\').Any(static part => part is "." or "..") ? "holds '.' or '..'" : null;
		if (fault is not null)
		{
			throw new StepFailureException($"Remote path '{path}' is not allowed: it {fault}.", failureDetails: null);
		}

		int slash = trimmed.LastIndexOf('/');
		return slash < 0
			? new RemoteName(path, ".", trimmed)
			: new RemoteName(path, trimmed[..slash].TrimEnd('/') is { Length: > 0 } folder ? folder : "/", trimmed[(slash + 1)..]);
	}

	private async Task<SftpMoveResultV1> MoveAsync(
		ISftpConnection server, SftpMoveRequestV1 request, RemoteName source, RemoteName destination, CancellationToken cancellationToken)
	{
		string? sourceFolder = await FindFolderAsync(server, source.Folder, cancellationToken).ConfigureAwait(false);
		SftpRemoteEntry? moved = sourceFolder is null
			? null
			: await FindEntryAsync(server, sourceFolder, source.Name, cancellationToken).ConfigureAwait(false);
		string? targetFolder = await FindFolderAsync(server, destination.Folder, cancellationToken).ConfigureAwait(false);
		SftpRemoteEntry? existing = targetFolder is null
			? null
			: await FindEntryAsync(server, targetFolder, destination.Name, cancellationToken).ConfigureAwait(false);

		if (moved is null)
		{
			// A move that runs again finds its source gone and the file at the destination
			return existing is { IsDirectory: false, IsLink: false }
				? new SftpMoveResultV1(request.Destination, AlreadyDone: true)
				: throw new StepFailureException($"Remote file '{source.Path}' does not exist.", failureDetails: null);
		}

		if (moved.IsLink || moved.IsDirectory)
		{
			throw new StepFailureException(
				moved.IsLink ? $"Remote path '{source.Path}' is a link, which is not moved." : $"Remote path '{source.Path}' is a folder.",
				failureDetails: null);
		}

		if (targetFolder is null)
		{
			throw new StepFailureException($"The folder of the destination '{destination.Path}' does not exist.", failureDetails: null);
		}

		string from = $"{sourceFolder}/{source.Name}";
		string to = $"{targetFolder}/{destination.Name}";

		// The canonical names, so that a link on the way to either does not make one file look like two
		if (string.Equals(from, to, StringComparison.Ordinal))
		{
			return new SftpMoveResultV1(request.Destination, AlreadyDone: true);
		}

		if (existing is null)
		{
			await RequireInPlaceAsync(server, sourceFolder!, cancellationToken).ConfigureAwait(false);
			await RequireInPlaceAsync(server, targetFolder, cancellationToken).ConfigureAwait(false);
			await server.RenameAsync(moved, to, cancellationToken).ConfigureAwait(false);
		}
		else
		{
			await ReplaceAsync(server, moved, existing, sourceFolder!, targetFolder, destination, request.Overwrite, cancellationToken)
				.ConfigureAwait(false);
		}

		return new SftpMoveResultV1(request.Destination, AlreadyDone: false);
	}

	// The old file is renamed aside and removed only once the source has taken its place, so a refused rename loses nothing
	private async Task ReplaceAsync(
		ISftpConnection server,
		SftpRemoteEntry moved,
		SftpRemoteEntry existing,
		string sourceFolder,
		string targetFolder,
		RemoteName destination,
		bool overwrite,
		CancellationToken cancellationToken)
	{
		if (existing.IsDirectory && !existing.IsLink)
		{
			throw new StepFailureException($"Destination '{destination.Path}' is a folder, which is not replaced.", failureDetails: null);
		}

		if (!overwrite)
		{
			throw new StepFailureException($"Destination '{destination.Path}' already exists. Set Overwrite to replace it.", failureDetails: null);
		}

		string to = $"{targetFolder}/{destination.Name}";
		if (SameIgnoringCase($"{sourceFolder}/{moved.Name}", to))
		{
			throw new StepFailureException(
				$"Destination '{destination.Path}' differs from the source only in letter case or Unicode form, so it may be the same file. It is not replaced.",
				failureDetails: null);
		}

		string aside = $"{REPLACED_PREFIX}{Guid.NewGuid():N}";
		await RequireInPlaceAsync(server, targetFolder, cancellationToken).ConfigureAwait(false);
		await server.RenameAsync(existing, $"{targetFolder}/{aside}", cancellationToken).ConfigureAwait(false);
		try
		{
			await RequireInPlaceAsync(server, sourceFolder, cancellationToken).ConfigureAwait(false);
			await RequireInPlaceAsync(server, targetFolder, cancellationToken).ConfigureAwait(false);
			await server.RenameAsync(moved, to, cancellationToken).ConfigureAwait(false);
		}
		catch
		{
			await PutBackAsync(server, targetFolder, aside, destination).ConfigureAwait(false);
			throw;
		}

		if (await FindEntryAsync(server, targetFolder, aside, cancellationToken).ConfigureAwait(false) is { } replaced)
		{
			await RemoveAsync(server, targetFolder, replaced, cancellationToken).ConfigureAwait(false);
		}
	}

	// Also after a cancellation: the destination is put back as it was
	private async Task PutBackAsync(ISftpConnection server, string folder, string aside, RemoteName destination)
	{
		try
		{
			if (await FindEntryAsync(server, folder, aside, CancellationToken.None).ConfigureAwait(false) is { } old)
			{
				await server.RenameAsync(old, $"{folder}/{destination.Name}", CancellationToken.None).ConfigureAwait(false);
			}
		}
		catch (Exception ex) when (ex is SshException or StepFailureException)
		{
			throw new StepFailureException(
				$"The move failed and the file at '{destination.Path}' could not be put back. It is in the same folder as '{aside}'.",
				failureDetails: null);
		}
	}

	private async Task<SftpDeleteResultV1> DeleteAsync(
		ISftpConnection server, SftpDeleteRequestV1 request, RemoteName target, CancellationToken cancellationToken)
	{
		string? folder = await FindFolderAsync(server, target.Folder, cancellationToken).ConfigureAwait(false);
		SftpRemoteEntry? found = folder is null
			? null
			: await FindEntryAsync(server, folder, target.Name, cancellationToken).ConfigureAwait(false);
		if (found is null)
		{
			return request.IgnoreMissing
				? new SftpDeleteResultV1(Deleted: false)
				: throw new StepFailureException($"Remote path '{target.Path}' does not exist.", failureDetails: null);
		}

		if (found is { IsDirectory: true, IsLink: false })
		{
			// The whole tree is read, and held to the limit, before anything is removed
			List<(SftpRemoteEntry Entry, string Folder)> tree = await ReadTreeAsync(server, found, request, cancellationToken).ConfigureAwait(false);

			// A folder is queued before what it holds, so the reverse order empties each one before it is removed
			for (int i = tree.Count - 1; i >= 0; i--)
			{
				await RemoveAsync(server, tree[i].Folder, tree[i].Entry, cancellationToken).ConfigureAwait(false);
			}
		}

		await RemoveAsync(server, folder!, found, cancellationToken).ConfigureAwait(false);
		return new SftpDeleteResultV1(Deleted: true);
	}

	private async Task<List<(SftpRemoteEntry Entry, string Folder)>> ReadTreeAsync(
		ISftpConnection server, SftpRemoteEntry top, SftpDeleteRequestV1 request, CancellationToken cancellationToken)
	{
		List<(SftpRemoteEntry Entry, string Folder)> tree = [];
		Queue<string> folders = new([top.FullName]);
		int visited = 0;
		while (folders.TryDequeue(out string? folder))
		{
			try
			{
				await foreach (SftpRemoteEntry entry in server.ListAsync(folder, cancellationToken).ConfigureAwait(false))
				{
					if (++visited > _sshOptions.MaxListVisitedEntries)
					{
						throw TooMany(request.RemotePath, _sshOptions.MaxListVisitedEntries, nameof(SshOptions.MaxListVisitedEntries));
					}

					RequireEntry(entry, folder);
					if (entry.Name is "." or "..")
					{
						continue;
					}

					if (!request.Recursive)
					{
						throw new StepFailureException(
							$"Remote folder '{request.RemotePath}' is not empty. Set Recursive to delete it with its content.", failureDetails: null);
					}

					if (tree.Count == _sshOptions.MaxDeleteEntries)
					{
						throw TooMany(request.RemotePath, _sshOptions.MaxDeleteEntries, nameof(SshOptions.MaxDeleteEntries));
					}

					if (entry.FullName.Length > MAX_PATH_LENGTH)
					{
						throw new StepFailureException($"The server returned a path longer than {MAX_PATH_LENGTH} characters.", failureDetails: null);
					}

					tree.Add((entry, folder));
					if (entry is { IsDirectory: true, IsLink: false })
					{
						folders.Enqueue(entry.FullName);
					}
				}
			}
			catch (SftpPathNotFoundException)
			{
				// Removed by someone else since it was listed
			}
		}

		return tree;
	}

	private static StepFailureException TooMany(string path, int limit, string option)
		=> new($"Remote folder '{path}' holds more than {limit} entries (SshOptions.{option}), so nothing was deleted.", failureDetails: null);

	// SFTP cannot hold a folder open, so it is looked at again right before an entry of it is removed
	private static async Task RemoveAsync(ISftpConnection server, string folder, SftpRemoteEntry entry, CancellationToken cancellationToken)
	{
		await RequireInPlaceAsync(server, folder, cancellationToken).ConfigureAwait(false);
		try
		{
			await server.DeleteAsync(entry, cancellationToken).ConfigureAwait(false);
		}
		catch (SftpPathNotFoundException)
		{
			// Already gone
		}
	}

	// A folder that is a link by now, or lies below one, has another canonical name
	private static async Task RequireInPlaceAsync(ISftpConnection server, string folder, CancellationToken cancellationToken)
	{
		string? now = await FindFolderAsync(server, folder.Length == 0 ? "/" : folder, cancellationToken).ConfigureAwait(false);
		if (!string.Equals(now, folder, StringComparison.Ordinal))
		{
			throw Changed();
		}
	}

	private static StepFailureException Changed()
		=> new("A folder on the server changed while the step ran.", failureDetails: null);

	/// <summary>Reads the canonical name of a folder, without a slash at the end, so that a name is added with one.</summary>
	private static async Task<string?> FindFolderAsync(ISftpConnection server, string path, CancellationToken cancellationToken)
		=> await server.FindAsync(path, cancellationToken).ConfigureAwait(false) is { IsDirectory: true } folder
			? folder.FullName.TrimEnd('/')
			: null;

	/// <summary>Finds an entry of a folder under its own name, which for a link is the link.</summary>
	/// <param name="server">The connection.</param>
	/// <param name="folder">The canonical folder, as <see cref="FindFolderAsync"/> returns it.</param>
	/// <param name="name">The name to find.</param>
	/// <param name="cancellationToken">The token of the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the entry, or <see langword="null"/> when the folder has none of that name.</returns>
	/// <exception cref="StepFailureException">The folder holds more entries than may be read, or an entry that cannot be one of it.</exception>
	private async Task<SftpRemoteEntry?> FindEntryAsync(ISftpConnection server, string folder, string name, CancellationToken cancellationToken)
	{
		int visited = 0;
		try
		{
			await foreach (SftpRemoteEntry entry in server.ListAsync(folder.Length == 0 ? "/" : folder, cancellationToken).ConfigureAwait(false))
			{
				if (++visited > _sshOptions.MaxListVisitedEntries)
				{
					throw new StepFailureException(
						$"'{name}' was not found among the first {_sshOptions.MaxListVisitedEntries} entries of its folder (SshOptions.MaxListVisitedEntries).",
						failureDetails: null);
				}

				RequireEntry(entry, folder);
				if (string.Equals(entry.Name, name, StringComparison.Ordinal))
				{
					return entry;
				}
			}
		}
		catch (SftpPathNotFoundException)
		{
			return null;
		}

		return null;
	}

	private static async Task<SftpCreateDirectoryResultV1> CreateEachAsync(
		ISftpConnection server, string folder, Stack<string> names, CancellationToken cancellationToken)
	{
		bool created = false;
		while (names.TryPop(out string? name))
		{
			folder = $"{folder}/{name}";
			try
			{
				await server.CreateDirectoryAsync(folder, cancellationToken).ConfigureAwait(false);
				created = true;
			}
			catch (SshException) when (!cancellationToken.IsCancellationRequested)
			{
				// Made by someone else meanwhile is as good
				if (await FindFolderAsync(server, folder, cancellationToken).ConfigureAwait(false) is null)
				{
					throw;
				}
			}
		}

		return new SftpCreateDirectoryResultV1(created);
	}

	private async Task<SftpCreateDirectoryResultV1> CreateDirectoryAsync(ISftpConnection server, RemoteName target, CancellationToken cancellationToken)
	{
		// Up from the folder that was asked for to the first one that is there
		Stack<string> missing = new();
		string path = target.Path.TrimEnd('/');
		RemoteName part = target;
		SftpRemoteEntry? found;
		while ((found = await server.FindAsync(path, cancellationToken).ConfigureAwait(false)) is null)
		{
			missing.Push(part.Name);
			path = part.Folder;
			if (path is "." or "/")
			{
				found = await server.FindAsync(path, cancellationToken).ConfigureAwait(false)
					?? throw new StepFailureException($"Remote folder '{path}' does not exist.", failureDetails: null);
				break;
			}

			part = Split(path);
		}

		if (!found.IsDirectory)
		{
			throw new StepFailureException($"Remote path '{path}' is not a folder.", failureDetails: null);
		}

		if (missing.Count == 0)
		{
			return new SftpCreateDirectoryResultV1(Created: false);
		}

		// Only the first missing name can be taken by a link that leads nowhere: what is made below it is new
		string folder = found.FullName.TrimEnd('/');
		if (await FindEntryAsync(server, folder, missing.Peek(), cancellationToken).ConfigureAwait(false) is { IsLink: true })
		{
			throw new StepFailureException(
				$"Remote path '{target.Path}' is not allowed: '{missing.Peek()}' is a link that leads to no folder.", failureDetails: null);
		}

		return await CreateEachAsync(server, folder, missing, cancellationToken).ConfigureAwait(false);
	}

	// The listed folder is canonical, so an entry is named in it and nowhere else
	private static void RequireEntry(SftpRemoteEntry entry, string folder)
	{
		RequireName(entry.Name);
		string named = FolderOf(entry);
		if (!string.Equals(named, folder, StringComparison.Ordinal))
		{
			RequireNoSlash(named, folder);
			throw Changed();
		}
	}

	// The part of a canonical name before the entry's own
	private static string FolderOf(SftpRemoteEntry entry)
		=> entry.FullName[..Math.Max(0, entry.FullName.Length - entry.Name.Length - 1)];

	// SSH.NET takes the name after the last slash, so a name the server sent with one shows as an entry from below the folder
	private static void RequireNoSlash(string named, string folder)
	{
		if (named.StartsWith(folder + "/", StringComparison.Ordinal))
		{
			throw new StepFailureException("The server returned a name that holds a slash.", failureDetails: null);
		}
	}

	// Ignores case and Unicode form, as some file systems do; here a wrong match only refuses
	private static bool SameIgnoringCase(string first, string second)
		=> string.Equals(Composed(first), Composed(second), StringComparison.OrdinalIgnoreCase);

	private static string Composed(string path)
	{
		try
		{
			return path.Normalize(NormalizationForm.FormC);
		}
		catch (ArgumentException)
		{
			// Half a surrogate pair has no other form
			return path;
		}
	}

	/// <summary>A path of a request, split.</summary>
	/// <param name="Path">The path as it was given.</param>
	/// <param name="Folder">The part before the name.</param>
	/// <param name="Name">The last part.</param>
	private readonly record struct RemoteName(string Path, string Folder, string Name);
}
