// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using FluentFTP.Exceptions;

namespace GoldBull.Workflow.Steps.Ftp.Internal;

// The steps that change the server. An entry is removed or renamed by its name in the current folder, once the server has said that the
// current folder is the one meant
internal sealed partial class FtpSteps
{
	// What a file replaced by a move is renamed to until the source has taken its place
	private const string REPLACED_PREFIX = ".replaced-";

	/// <inheritdoc/>
	public Task<FtpMoveResultV1> MoveV1Async(FtpMoveRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return RunAsync(request.Connection, context, () => Move(request), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<FtpDeleteResultV1> DeleteV1Async(FtpDeleteRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return RunAsync(request.Connection, context, () => Delete(request), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<FtpCreateDirectoryResultV1> CreateDirectoryV1Async(
		FtpCreateDirectoryRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return RunAsync(request.Connection, context, () => Create(request), cancellationToken);
	}

	private Func<IFtpConnection, CancellationToken, Task<FtpMoveResultV1>> Move(FtpMoveRequestV1 request)
	{
		RemoteName source = Split(request.Source);
		RemoteName destination = Split(request.Destination);
		RequireNewName(destination.Name, destination.Path);
		return (session, cancellationToken) => MoveAsync(session, request, source, destination, cancellationToken);
	}

	private Func<IFtpConnection, CancellationToken, Task<FtpDeleteResultV1>> Delete(FtpDeleteRequestV1 request)
	{
		RemoteName target = Split(request.RemotePath);
		return (session, cancellationToken) => DeleteAsync(session, request, target, cancellationToken);
	}

	private Func<IFtpConnection, CancellationToken, Task<FtpCreateDirectoryResultV1>> Create(FtpCreateDirectoryRequestV1 request)
	{
		RemoteName target = Split(request.RemotePath);
		return (session, cancellationToken) => CreateAsync(session, target, cancellationToken);
	}

	// Splits a path into the folder and the name, refusing one that could mean something else than its own last part
	private static RemoteName Split(string path)
	{
		RequirePath(path);
		string trimmed = path.TrimEnd('/');

		// A backslash separates names on a Windows server, so it counts here too
		string? fault = trimmed.Length == 0
			? "is the root"
			: trimmed.Split('/', '\\').Any(static part => part is "." or "..") ? "holds '.' or '..'" : null;
		if (fault is not null)
		{
			throw Refused($"Remote path '{path}' is not allowed: it {fault}.");
		}

		int slash = trimmed.LastIndexOf('/');
		return slash < 0
			? new RemoteName(path, ".", trimmed)
			: new RemoteName(path, trimmed[..slash].TrimEnd('/') is { Length: > 0 } folder ? folder : "/", trimmed[(slash + 1)..]);
	}

	// pure-ftpd stores "_" for a space at either end of a new name, so the entry would get another name, maybe that of another entry
	private static void RequireNewName(string name, string path)
	{
		if (name.StartsWith(' ') || name.EndsWith(' '))
		{
			throw Refused($"Remote path '{path}' is not allowed: a new name may not begin or end with a space, which a server can change.");
		}
	}

	private async Task<FtpMoveResultV1> MoveAsync(
		IFtpConnection session, FtpMoveRequestV1 request, RemoteName source, RemoteName destination, CancellationToken cancellationToken)
	{
		string? sourceFolder = await session.EnterAsync(source.Folder, cancellationToken).ConfigureAwait(false);
		FtpRemoteEntry? moved = sourceFolder is null
			? null
			: await FindEntryAsync(session, source.Name, cancellationToken).ConfigureAwait(false);
		string? targetFolder = await session.EnterAsync(destination.Folder, cancellationToken).ConfigureAwait(false);
		FtpRemoteEntry? existing = targetFolder is null
			? null
			: await FindEntryAsync(session, destination.Name, cancellationToken).ConfigureAwait(false);

		if (moved is null)
		{
			// A move that runs again finds its source gone and the file at the destination
			return existing is { IsDirectory: false, IsLink: false }
				? new FtpMoveResultV1(request.Destination, AlreadyDone: true)
				: throw Refused($"Remote file '{source.Path}' does not exist.");
		}

		if (moved.IsLink || moved.IsDirectory)
		{
			throw Refused(moved.IsLink ? $"Remote path '{source.Path}' is a link, which is not moved." : $"Remote path '{source.Path}' is a folder.");
		}

		if (targetFolder is null)
		{
			throw Refused($"The folder of the destination '{destination.Path}' does not exist.");
		}

		// The names the server gives the folders, so that a link on the way to either does not make one file look like two
		if (string.Equals(Join(sourceFolder!, source.Name), Join(targetFolder, destination.Name), StringComparison.Ordinal))
		{
			return new FtpMoveResultV1(request.Destination, AlreadyDone: true);
		}

		MovePlaces places = new(sourceFolder!, targetFolder, source.Name, destination);
		if (existing is null)
		{
			await RequireInAsync(session, targetFolder, cancellationToken).ConfigureAwait(false);
			await PutInPlaceAsync(session, places, cancellationToken).ConfigureAwait(false);
		}
		else
		{
			await ReplaceAsync(session, places, existing, request.Overwrite, cancellationToken).ConfigureAwait(false);
		}

		return new FtpMoveResultV1(request.Destination, AlreadyDone: false);
	}

	// Renames the source to the destination, from its own folder
	private static async Task PutInPlaceAsync(IFtpConnection session, MovePlaces places, CancellationToken cancellationToken)
	{
		await RequireInAsync(session, places.SourceFolder, cancellationToken).ConfigureAwait(false);
		string to = string.Equals(places.SourceFolder, places.TargetFolder, StringComparison.Ordinal)
			? "./" + places.Destination.Name
			: Join(places.TargetFolder, places.Destination.Name);
		await session.RenameAsync(places.Source, to, cancellationToken).ConfigureAwait(false);
	}

	// The old file is renamed aside and removed only once the source has taken its place, so a refused rename loses nothing
	private async Task ReplaceAsync(
		IFtpConnection session, MovePlaces places, FtpRemoteEntry existing, bool overwrite, CancellationToken cancellationToken)
	{
		RemoteName destination = places.Destination;
		if (existing.IsDirectory && !existing.IsLink)
		{
			throw Refused($"Destination '{destination.Path}' is a folder, which is not replaced.");
		}

		if (!overwrite)
		{
			throw Refused($"Destination '{destination.Path}' already exists. Set Overwrite to replace it.");
		}

		if (SameIgnoringCase(Join(places.SourceFolder, places.Source), Join(places.TargetFolder, destination.Name)))
		{
			throw Refused(
				$"Destination '{destination.Path}' differs from the source only in letter case or Unicode form, so it may be the same file. It is not replaced.");
		}

		string aside = $"{REPLACED_PREFIX}{Guid.NewGuid():N}";
		await RequireInAsync(session, places.TargetFolder, cancellationToken).ConfigureAwait(false);
		await session.RenameAsync(existing.Name, "./" + aside, cancellationToken).ConfigureAwait(false);
		bool placed = false;
		try
		{
			await RequireInAsync(session, places.TargetFolder, cancellationToken).ConfigureAwait(false);
			await PutInPlaceAsync(session, places, cancellationToken).ConfigureAwait(false);
			placed = true;
		}
		finally
		{
			// Also after a cancellation: the destination is put back as it was
			if (!placed)
			{
				await PutBackAsync(session, places.TargetFolder, aside, destination).ConfigureAwait(false);
			}
		}

		await RequireInAsync(session, places.TargetFolder, cancellationToken).ConfigureAwait(false);
		if (await FindEntryAsync(session, aside, cancellationToken).ConfigureAwait(false) is { } replaced)
		{
			await RemoveAsync(session, places.TargetFolder, replaced, cancellationToken).ConfigureAwait(false);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever failed, the caller has to know where the file is.")]
	private async Task PutBackAsync(IFtpConnection session, string folder, string aside, RemoteName destination)
	{
		try
		{
			await RequireInAsync(session, folder, CancellationToken.None).ConfigureAwait(false);
			if (await FindEntryAsync(session, aside, CancellationToken.None).ConfigureAwait(false) is not null)
			{
				await session.RenameAsync(aside, "./" + destination.Name, CancellationToken.None).ConfigureAwait(false);
			}
		}
		catch (Exception)
		{
			throw Refused($"The move failed and the file at '{destination.Path}' could not be put back. It is in the same folder as '{aside}'.");
		}
	}

	private async Task<FtpDeleteResultV1> DeleteAsync(
		IFtpConnection session, FtpDeleteRequestV1 request, RemoteName target, CancellationToken cancellationToken)
	{
		string? folder = await session.EnterAsync(target.Folder, cancellationToken).ConfigureAwait(false);
		FtpRemoteEntry? found = folder is null
			? null
			: await FindEntryAsync(session, target.Name, cancellationToken).ConfigureAwait(false);
		if (found is null)
		{
			return request.IgnoreMissing
				? new FtpDeleteResultV1(Deleted: false)
				: throw Refused($"Remote path '{target.Path}' does not exist.");
		}

		if (found is { IsDirectory: true, IsLink: false })
		{
			// The whole tree is read, and held to the limit, before anything is removed
			List<(FtpRemoteEntry Entry, string Folder)> tree =
				await ReadTreeAsync(session, Join(folder!, found.Name), request, cancellationToken).ConfigureAwait(false);

			// A folder is queued before what it holds, so the reverse order empties each one before it is removed
			for (int i = tree.Count - 1; i >= 0; i--)
			{
				await RemoveAsync(session, tree[i].Folder, tree[i].Entry, cancellationToken).ConfigureAwait(false);
			}
		}

		await RemoveAsync(session, folder!, found, cancellationToken).ConfigureAwait(false);
		return new FtpDeleteResultV1(Deleted: true);
	}

	private async Task<List<(FtpRemoteEntry Entry, string Folder)>> ReadTreeAsync(
		IFtpConnection session, string top, FtpDeleteRequestV1 request, CancellationToken cancellationToken)
	{
		List<(FtpRemoteEntry Entry, string Folder)> tree = [];
		Queue<string> folders = new([top]);
		int visited = 0;
		while (folders.TryDequeue(out string? folder))
		{
			string? entered = await session.EnterAsync(folder, cancellationToken).ConfigureAwait(false);
			if (entered is null)
			{
				// Removed by someone else since it was listed
				continue;
			}

			// A link that a server lists as a folder leads elsewhere, and so does a folder that became one
			if (!string.Equals(entered, folder, StringComparison.Ordinal))
			{
				throw Changed();
			}

			await foreach (FtpRemoteEntry entry in session.ListAsync(cancellationToken).ConfigureAwait(false))
			{
				if (++visited > options.MaxListVisitedEntries)
				{
					throw TooMany(request.RemotePath, options.MaxListVisitedEntries, nameof(FtpStepOptions.MaxListVisitedEntries));
				}

				RequireName(entry.Name);
				if (entry.Name is "." or "..")
				{
					continue;
				}

				if (!request.Recursive)
				{
					throw Refused($"Remote folder '{request.RemotePath}' is not empty. Set Recursive to delete it with its content.");
				}

				if (tree.Count == options.MaxDeleteEntries)
				{
					throw TooMany(request.RemotePath, options.MaxDeleteEntries, nameof(FtpStepOptions.MaxDeleteEntries));
				}

				string path = Join(folder, entry.Name);
				if (path.Length > MAX_PATH_LENGTH)
				{
					throw Refused($"The server returned a path longer than {MAX_PATH_LENGTH} characters.");
				}

				tree.Add((entry, folder));
				if (entry is { IsDirectory: true, IsLink: false })
				{
					folders.Enqueue(path);
				}
			}
		}

		return tree;
	}

	private static StepFailureException TooMany(string path, int limit, string option)
		=> Refused($"Remote folder '{path}' holds more than {limit} entries (FtpStepOptions.{option}), so nothing was deleted.");

	private async Task RemoveAsync(IFtpConnection session, string folder, FtpRemoteEntry entry, CancellationToken cancellationToken)
	{
		await RequireInAsync(session, folder, cancellationToken).ConfigureAwait(false);
		try
		{
			await session.DeleteAsync(entry, cancellationToken).ConfigureAwait(false);
		}
		catch (FtpCommandException) when (!cancellationToken.IsCancellationRequested)
		{
			// The reply does not say why; an entry that is gone meanwhile is as good as removed
			if (await FindEntryAsync(session, entry.Name, cancellationToken).ConfigureAwait(false) is not null)
			{
				throw;
			}
		}
	}

	// Makes a folder the current one, and refuses one that is a link by now, or lies below one: the server names it otherwise
	private static async Task RequireInAsync(IFtpConnection session, string folder, CancellationToken cancellationToken)
	{
		if (!string.Equals(await session.EnterAsync(folder, cancellationToken).ConfigureAwait(false), folder, StringComparison.Ordinal))
		{
			throw Changed();
		}
	}

	private static StepFailureException Changed() => Refused("A folder on the server is a link or changed while the step ran.");

	// An entry of the current folder under its own name, which for a link is the link
	private async Task<FtpRemoteEntry?> FindEntryAsync(IFtpConnection session, string name, CancellationToken cancellationToken)
	{
		if (session.Describes)
		{
			return await session.StatAsync(name, cancellationToken).ConfigureAwait(false);
		}

		// Read to the end, so that the session can go on
		FtpRemoteEntry? match = null;
		int visited = 0;
		await foreach (FtpRemoteEntry entry in session.ListAsync(cancellationToken).ConfigureAwait(false))
		{
			if (++visited > options.MaxListVisitedEntries)
			{
				throw NotAmongFirst(name, options.MaxListVisitedEntries);
			}

			if (string.Equals(entry.Name, name, StringComparison.Ordinal))
			{
				match = entry;
			}
		}

		return match;
	}

	/// <summary>Creates the failure of a search for one entry in a folder that holds more than is read.</summary>
	/// <param name="name">The name searched for.</param>
	/// <param name="limit">The most entries that are read.</param>
	/// <returns>The failure.</returns>
	internal static StepFailureException NotAmongFirst(string name, int limit)
		=> Refused($"'{name}' was not found among the first {limit} entries of its folder (FtpStepOptions.MaxListVisitedEntries).");

	private async Task<FtpCreateDirectoryResultV1> CreateAsync(IFtpConnection session, RemoteName target, CancellationToken cancellationToken)
	{
		// Up from the folder that was asked for to the first one that is there
		Stack<string> missing = new();
		string path = target.Path.TrimEnd('/');
		RemoteName part = target;
		FtpRemoteEntry? found;
		while ((found = await session.FindAsync(path, options.MaxListVisitedEntries, cancellationToken).ConfigureAwait(false)) is null)
		{
			RequireNewName(part.Name, target.Path);
			missing.Push(part.Name);
			path = part.Folder;
			if (path is "." or "/")
			{
				found = await session.FindAsync(path, options.MaxListVisitedEntries, cancellationToken).ConfigureAwait(false)
					?? throw Refused($"Remote folder '{path}' does not exist.");
				break;
			}

			part = Split(path);
		}

		if (!found.IsDirectory)
		{
			throw Refused($"Remote path '{path}' is not a folder.");
		}

		if (missing.Count == 0)
		{
			return new FtpCreateDirectoryResultV1(Created: false);
		}

		// Only the first missing name can be taken by a link that leads nowhere: what is made below it is new
		string folder = await session.EnterAsync(path, cancellationToken).ConfigureAwait(false) ?? throw Changed();
		if (await FindEntryAsync(session, missing.Peek(), cancellationToken).ConfigureAwait(false) is { IsLink: true })
		{
			throw Refused($"Remote path '{target.Path}' is not allowed: '{missing.Peek()}' is a link that leads to no folder.");
		}

		bool created = false;
		while (missing.TryPop(out string? name))
		{
			folder = Join(folder, name);
			try
			{
				await session.CreateDirectoryAsync(folder, cancellationToken).ConfigureAwait(false);
				created = true;
			}
			catch (FtpCommandException) when (!cancellationToken.IsCancellationRequested)
			{
				// Made by someone else meanwhile is as good
				if (await session.EnterAsync(folder, cancellationToken).ConfigureAwait(false) is null)
				{
					throw;
				}
			}
		}

		return new FtpCreateDirectoryResultV1(created);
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

	private readonly record struct RemoteName(string Path, string Folder, string Name);

	private readonly record struct MovePlaces(string SourceFolder, string TargetFolder, string Source, RemoteName Destination);
}
