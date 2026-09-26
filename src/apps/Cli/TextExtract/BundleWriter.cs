// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// Writes the bundle to the output directory.
/// </summary>
/// <remarks>
/// <para>
/// The files are written byte for byte; nothing here translates a line end or adds a byte-order mark. The writer deletes
/// only files a previous run could have written (see <see cref="BundleNames.IsBundleFile"/>) and leaves every other file
/// and every directory of the output directory alone.
/// </para>
/// <para>
/// The new files are written first, under temporary names in the output directory, and only when every one of them is on
/// disk are the stale files of the earlier bundle deleted and the new files moved to their names. A write that fails (a
/// full disk, a name that cannot be created, a permission problem) therefore leaves the earlier bundle as it was and removes
/// the temporary files again. Moving the files into place is the one step that is not a single operation: it can still
/// fail midway, and then the output directory holds some new files beside the old ones.
/// </para>
/// </remarks>
internal static class BundleWriter
{
	/// <summary>
	/// Determines, without creating anything, whether the output directory exists or can be created.
	/// </summary>
	/// <param name="outputDirectory">The path of the output directory.</param>
	/// <returns>
	/// <see langword="true"/> when the path is a directory, or does not exist and its nearest existing ancestor is a
	/// directory; <see langword="false"/> when the path is empty or malformed, is a file, or lies below a file.
	/// </returns>
	/// <remarks>
	/// The answer predicts the creation of the directory by the file system's structure only; a permission problem shows
	/// when the directory is actually created.
	/// </remarks>
	internal static bool CanCreateDirectory(string outputDirectory)
	{
		ArgumentNullException.ThrowIfNull(outputDirectory);

		string? current;
		try
		{
			current = Path.GetFullPath(outputDirectory);
		}
		catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
		{
			return false;
		}

		while (current is not null)
		{
			if (Directory.Exists(current))
			{
				return true;
			}

			if (File.Exists(current))
			{
				return false;
			}

			current = Path.GetDirectoryName(current);
		}

		return false;
	}

	/// <summary>
	/// Creates the output directory when needed, writes the bundle, deletes the stale files of a previous run and moves the new files into place.
	/// </summary>
	/// <param name="outputDirectory">The path of the output directory.</param>
	/// <param name="files">The files of the bundle.</param>
	/// <param name="error">A one-line reason when the directory could not be created or a file could not be deleted or written; otherwise <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when the bundle was written.</returns>
	internal static bool TryWrite(string outputDirectory, IReadOnlyList<BundleFile> files, [NotNullWhen(false)] out string? error)
	{
		ArgumentNullException.ThrowIfNull(outputDirectory);
		ArgumentNullException.ThrowIfNull(files);

		try
		{
			Directory.CreateDirectory(outputDirectory);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
		{
			error = "cannot write the bundle to '" + outputDirectory + "': " + ex.Message;
			return false;
		}

		List<(string Staged, string Final)> staged = new(files.Count);
		try
		{
			string suffix = ".tmp-" + Guid.NewGuid().ToString("N");
			foreach (BundleFile file in files)
			{
				string target = Path.Combine(outputDirectory, file.Name);
				string stagedPath = target + suffix;
				File.WriteAllBytes(stagedPath, file.Content);
				staged.Add((stagedPath, target));
			}

			HashSet<string> keep = new(files.Select(static file => file.Name), StringComparer.Ordinal);
			foreach (string path in Directory.GetFiles(outputDirectory))
			{
				string name = Path.GetFileName(path);
				if (BundleNames.IsBundleFile(name) && !keep.Contains(name))
				{
					File.Delete(path);
				}
			}

			foreach ((string stagedPath, string target) in staged)
			{
				File.Move(stagedPath, target, overwrite: true);
			}
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
		{
			DeleteQuietly(staged);
			error = "cannot write the bundle to '" + outputDirectory + "': " + ex.Message;
			return false;
		}

		error = null;
		return true;
	}

	// Removes the staged files that were not moved into place; a file that cannot be removed is left, since the write has failed already and its error is the one to report.
	private static void DeleteQuietly(List<(string Staged, string Final)> staged)
	{
		foreach ((string stagedPath, _) in staged)
		{
			try
			{
				File.Delete(stagedPath);
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				// Nothing more can be done for this file.
			}
		}
	}
}
