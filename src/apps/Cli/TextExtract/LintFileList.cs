// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// Turns the paths of the <c>lint</c> command into the list of template files to read.
/// </summary>
/// <remarks>
/// <para>
/// A path that names a file gives that file, whatever its name. A path that names a directory gives every file below it, at any
/// depth and hidden files included, whose name ends with <see cref="BundleNames.TEMPLATE_EXTENSION"/> (an ordinal comparison, so
/// the catalog of a bundle and the other files of it are skipped), in the ordinal order of the path inside the directory with
/// <c>/</c> as the separator, so the order does not depend on the platform or on the order in which the file system lists. The
/// paths are taken in the order given. A file that is reached more than once is listed once, at its first place; a link to a file
/// is the file it points to. A link to a directory that is met inside a searched directory is not followed, so a link back to a
/// parent cannot make the search loop; a link to a directory that a path names is searched like the directory. A directory
/// without a template file is refused, so that a mistyped location cannot pass as a clean run.
/// </para>
/// </remarks>
internal static class LintFileList
{
	/// <summary>
	/// Lists the files of the paths.
	/// </summary>
	/// <param name="paths">The paths of the command line, in the order given.</param>
	/// <param name="files">The files to read when every path can be used; otherwise <see langword="null"/>.</param>
	/// <param name="error">A one-line reason for the first path that cannot be used; otherwise <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when every path can be used.</returns>
	/// <remarks>
	/// A path cannot be used when it is neither a file nor a directory, when a directory cannot be listed, or when a directory holds no
	/// file whose name ends with <see cref="BundleNames.TEMPLATE_EXTENSION"/>. The paths are checked in the order given and the
	/// first failure is the one reported.
	/// </remarks>
	internal static bool TryCollect(
		IReadOnlyList<string> paths,
		[NotNullWhen(true)] out IReadOnlyList<LintFile>? files,
		[NotNullWhen(false)] out string? error)
	{
		ArgumentNullException.ThrowIfNull(paths);

		files = null;

		StringComparer comparer = OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;
		HashSet<string> seen = new(comparer);
		List<LintFile> collected = [];

		foreach (string path in paths)
		{
			if (File.Exists(path))
			{
				Add(path, seen, collected);
			}
			else if (Directory.Exists(path))
			{
				if (!TryListDirectory(path, out List<string>? found, out error))
				{
					return false;
				}

				if (found.Count == 0)
				{
					error = "the directory '" + path + "' holds no file whose name ends with '" + BundleNames.TEMPLATE_EXTENSION + "'";
					return false;
				}

				foreach (string file in found)
				{
					Add(file, seen, collected);
				}
			}
			else
			{
				error = "the path '" + path + "' does not exist";
				return false;
			}
		}

		files = collected;
		error = null;
		return true;
	}

	private static void Add(string path, HashSet<string> seen, List<LintFile> collected)
	{
		if (seen.Add(Identify(path)))
		{
			collected.Add(new LintFile { Path = path });
		}
	}

	// The full path of the file, or of the file it links to: two paths with the same identity are one template.
	private static string Identify(string path)
	{
		string full = Path.GetFullPath(path);
		try
		{
			return new FileInfo(full).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? full;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			return full;
		}
	}

	private static bool TryListDirectory(
		string directory,
		[NotNullWhen(true)] out List<string>? found,
		[NotNullWhen(false)] out string? error)
	{
		List<(string Key, string Path)> listed = [];
		if (!TryWalk(directory, directory, listed, out error))
		{
			found = null;
			return false;
		}

		listed.Sort(static (left, right) => string.CompareOrdinal(left.Key, right.Key));
		found = [.. listed.Select(static entry => entry.Path)];
		error = null;
		return true;
	}

	// Collects the template files of a directory and, below it, of every directory that is not a link.
	private static bool TryWalk(string directory, string root, List<(string Key, string Path)> listed, [NotNullWhen(false)] out string? error)
	{
		EnumerationOptions options = new()
		{
			AttributesToSkip = FileAttributes.None,
			IgnoreInaccessible = false,
			MatchType = MatchType.Simple,
			RecurseSubdirectories = false,
		};

		List<string> subdirectories = [];
		try
		{
			foreach (string file in Directory.EnumerateFiles(directory, "*", options))
			{
				if (file.EndsWith(BundleNames.TEMPLATE_EXTENSION, StringComparison.Ordinal))
				{
					string key = Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/');
					listed.Add((key, file));
				}
			}

			foreach (string subdirectory in Directory.EnumerateDirectories(directory, "*", options))
			{
				if (new DirectoryInfo(subdirectory).LinkTarget is null)
				{
					subdirectories.Add(subdirectory);
				}
			}
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			error = "cannot list the directory '" + directory + "': " + ex.Message;
			return false;
		}

		foreach (string subdirectory in subdirectories)
		{
			if (!TryWalk(subdirectory, root, listed, out error))
			{
				return false;
			}
		}

		error = null;
		return true;
	}
}
