// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Files.Internal;

/// <summary>Archive.</summary>
internal sealed partial class FilesSteps
{
	private async Task<FileArchiveResultV1> ArchiveAsync(FileArchiveRequestV1 request, CancellationToken cancellationToken)
	{
		if (!Enum.IsDefined(request.Format))
		{
			throw Refusal.Because("The format is not one of Zip, Tar, TarGz and GZip.");
		}

		if (request.Sources is not { Count: > 0 } requested)
		{
			throw Refusal.Because("Give at least one source.");
		}

		if (requested.Count > options.MaxArchiveEntries)
		{
			throw Refusal.Because($"The archive would hold more than {options.MaxArchiveEntries} entries.");
		}

		// Every path is judged before anything is opened
		List<(string Requested, string Path)> sources =
			[.. requested.Select(source => (source, Path.TrimEndingDirectorySeparator(Resolve(source, ConfinedPathIntent.Read))))];
		string destination = Resolve(request.Destination, ConfinedPathIntent.Write);
		RequireApart(destination, sources.Select(static source => source.Path));

		UnixFileMode? replaced = null;
		if (FileContent.Attributes(destination) is { } existing)
		{
			if ((existing & FileAttributes.Directory) != 0)
			{
				throw Refusal.Because($"'{destination}' is a folder.");
			}

			if (!request.Overwrite)
			{
				throw Refusal.Because($"'{destination}' exists and may not be replaced.");
			}

			replaced = FileContent.ModeOf(destination);
		}

		if (request.Format == FileArchiveFormat.GZip && (sources.Count != 1 || !FileContent.IsFile(sources[0].Path)))
		{
			throw Refusal.Because("GZip takes exactly one file.");
		}

		// The list is complete before the archive's temporary file exists, so that file cannot be in it
		ArchiveContents contents = Gather(sources, cancellationToken);
		long byteCount = await StoreAsync(
			request.Destination,
			destination,
			request.Overwrite,
			mode: null,
			(target, token) =>
			{
				FileContent.Restrict(target, replaced, contents.CommonMode);
				return ArchiveWriter.WriteAsync(target, request.Format, contents.Items, Packing(), options.MaxFileBytes, token);
			},
			cancellationToken).ConfigureAwait(false);

		return new FileArchiveResultV1(destination, contents.FileCount, byteCount);
	}

	private ArchiveContents Gather(List<(string Requested, string Path)> sources, CancellationToken cancellationToken)
	{
		ArchiveContents contents = new(options.MaxArchiveEntries, options.MaxFileBytes);
		HashSet<string> names = new(StringComparer.Ordinal);
		foreach ((string requested, string path) in sources)
		{
			// The name as the request gave it, which for a link is not that of its target
			string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(requested)));
			if (name.Length == 0)
			{
				throw Refusal.Because($"'{requested}' has no name to store it under.");
			}

			if (!names.Add(name))
			{
				throw Refusal.Because($"Two sources are named '{name}'.");
			}

			FileAttributes attributes = FileContent.Attributes(path) ?? throw Refusal.Because($"'{path}' does not exist.");
			if ((attributes & FileAttributes.Directory) == 0)
			{
				contents.Add(name, new FileInfo(path));
			}
			else
			{
				GatherFolder(contents, name, new DirectoryInfo(path), cancellationToken);
			}
		}

		return contents;
	}

	private void GatherFolder(ArchiveContents contents, string name, DirectoryInfo folder, CancellationToken cancellationToken)
	{
		contents.Add(name, folder);
		Stack<(string Name, DirectoryInfo Folder)> pending = new([(name, folder)]);
		while (pending.TryPop(out (string Name, DirectoryInfo Folder) current))
		{
			RequireUnchanged(current.Folder.FullName);
			foreach (FileSystemInfo entry in current.Folder.EnumerateFileSystemInfos("*", _everyEntry))
			{
				cancellationToken.ThrowIfCancellationRequested();

				// A link is left out, and with it whatever it leads to
				if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
				{
					continue;
				}

				string entryName = $"{current.Name}/{entry.Name}";
				contents.Add(entryName, entry);
				if (entry is DirectoryInfo subfolder)
				{
					pending.Push((entryName, subfolder));
				}
			}
		}
	}

	// Opens the files of one archive, whose contents together stay within the file limit also when a file grew since it was listed
	private Func<string, FixedLengthStream> Packing()
	{
		long left = options.MaxFileBytes;
		return path =>
		{
			RequireUnchanged(path);
			FileStream file = FileContent.Open(path, options.MaxFileBytes);
			long length = file.Length;
			if (length > left)
			{
				file.Dispose();
				throw Refusal.TooLarge(options.MaxFileBytes);
			}

			left -= length;
			return new FixedLengthStream(file, length);
		};
	}

	// A path that was found without any link on the way must still be one, or its content may be that of a place outside the roots
	private void RequireUnchanged(string path)
	{
		if (!string.Equals(Resolve(path, ConfinedPathIntent.Read), path, StringComparison.Ordinal))
		{
			throw Refusal.Because($"'{path}' changed while the step ran.");
		}
	}

	// Packing a folder into itself would take in the previous archive, and packing onto a source would lose it
	private static void RequireApart(string destination, IEnumerable<string> sources)
	{
		string place = Place(destination);
		foreach (string source in sources)
		{
			if (Holds(source, destination) || Holds(RealPath(source), place))
			{
				throw Refusal.Because($"'{destination}' is a source or lies inside one.");
			}
		}
	}
}
