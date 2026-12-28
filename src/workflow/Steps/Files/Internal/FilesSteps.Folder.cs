// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.IO.Enumeration;
using System.Text;

namespace GoldBull.Workflow.Steps.Files.Internal;

/// <summary>Delete and list.</summary>
internal sealed partial class FilesSteps
{
	// Matching costs the length of the pattern times that of each name
	private const int MAX_PATTERN_LENGTH = 1_024;

	private static readonly EnumerationOptions _everyEntry = new() { AttributesToSkip = 0, IgnoreInaccessible = false };

	private FileDeleteResultV1 Delete(FileDeleteRequestV1 request)
	{
		string path = Resolve(request.Path, ConfinedPathIntent.Write, followLastSegment: false);
		RequireNoRoot(path);

		if (FileContent.Attributes(path) is not { } attributes)
		{
			return request.IgnoreMissing ? new FileDeleteResultV1(Deleted: false) : throw Refusal.Because($"'{path}' does not exist.");
		}

		bool isFolder = (attributes & FileAttributes.Directory) != 0;
		bool isLink = (attributes & FileAttributes.ReparsePoint) != 0;

		// Only a link itself goes: Unix removes one that leads to a folder as a file, Windows as an empty folder
		if (isFolder && (!isLink || OperatingSystem.IsWindows()))
		{
			Directory.Delete(path, request.Recursive && !isLink);
		}
		else
		{
			File.Delete(path);
		}

		return new FileDeleteResultV1(Deleted: true);
	}

	private FileListResultV1 List(FileListRequestV1 request, CancellationToken cancellationToken)
	{
		string folder = Resolve(request.Path, ConfinedPathIntent.Read);
		if (request.MaxEntries <= 0)
		{
			throw Refusal.Because("MaxEntries must be greater than zero.");
		}

		if (request.Pattern?.Length > MAX_PATTERN_LENGTH)
		{
			throw Refusal.Because($"Pattern is longer than {MAX_PATTERN_LENGTH} characters.");
		}

		if (FileContent.Attributes(folder) is not { } attributes || (attributes & FileAttributes.Directory) == 0)
		{
			throw Refusal.Because($"'{folder}' is not a folder.");
		}

		int limit = Math.Min(request.MaxEntries ?? options.MaxListEntries, options.MaxListEntries);
		List<FileEntryV1> entries = [];
		Queue<DirectoryInfo> folders = new([new DirectoryInfo(folder)]);
		bool below = false;
		int visited = 0;
		while (folders.TryDequeue(out DirectoryInfo? current))
		{
			// A folder may have become a link since it was listed
			if (below)
			{
				current.Refresh();
				if (!current.Exists || (current.Attributes & FileAttributes.ReparsePoint) != 0)
				{
					continue;
				}
			}

			below = true;
			foreach (FileSystemInfo entry in current.EnumerateFileSystemInfos("*", _everyEntry))
			{
				cancellationToken.ThrowIfCancellationRequested();
				if (++visited > options.MaxListVisitedEntries)
				{
					return new FileListResultV1(entries, Truncated: true);
				}

				bool isLink = (entry.Attributes & FileAttributes.ReparsePoint) != 0;
				if (request.Recursive && !isLink && entry is DirectoryInfo subfolder)
				{
					folders.Enqueue(subfolder);
				}

				if (request.Pattern is not null && !FileSystemName.MatchesSimpleExpression(request.Pattern, entry.Name, OperatingSystem.IsWindows()))
				{
					continue;
				}

				if (entries.Count == limit)
				{
					return new FileListResultV1(entries, Truncated: true);
				}

				entries.Add(new FileEntryV1(
					entry.Name,
					entry.FullName,
					entry is DirectoryInfo,
					entry is FileInfo file && !isLink ? file.Length : 0,
					new DateTimeOffset(entry.LastWriteTimeUtc, TimeSpan.Zero)));
			}
		}

		return new FileListResultV1(entries, Truncated: false);
	}

	// A root, and a folder that holds one, stays. They are compared as written and by their real places, as a root may be configured
	// through a link. Ignoring case on every platform can only refuse more.
	private void RequireNoRoot(string path)
	{
		string place = Place(path);
		foreach (string root in options.AllowedRoots.Concat(options.ReadOnlyRoots))
		{
			string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
			if (Holds(path, full) || Holds(place, RealPath(full)))
			{
				throw Refusal.Because($"'{path}' is a root or holds one, which is never removed.");
			}
		}
	}

	// The real place of a path whose last part is taken as it is named
	private static string Place(string path)
		=> Path.GetDirectoryName(path) is { } parent ? Path.Join(RealPath(parent), Path.GetFileName(path)) : path;

	// Ignores case and Unicode form on every platform, as some file systems do; here a wrong match only refuses
	private static bool Holds(string folder, string path)
	{
		string holder = Composed(folder);
		string held = Composed(path);
		return held.StartsWith(holder, StringComparison.OrdinalIgnoreCase)
			&& (held.Length == holder.Length || Path.EndsInDirectorySeparator(holder) || held[holder.Length] == Path.DirectorySeparatorChar);
	}

	// macOS takes the composed and the decomposed form of a name for the same file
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

	// With the volume as the only root the resolver follows every link on the way, also those above a configured root
	private static string RealPath(string path)
		=> new ConfinedPathResolver([Path.GetPathRoot(path) ?? path]).Resolve(path, ConfinedPathIntent.Read);
}
