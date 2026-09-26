// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// The entries of the source directory, sorted into the template files, the files that are read or copied by name, and the
/// entries that are ignored.
/// </summary>
/// <remarks>
/// <para>
/// The directory is not searched recursively. Every entry directly in it is classified by its exact (case-sensitive)
/// name: a file whose name ends with <see cref="BundleNames.SOURCE_EXTENSION"/> is a template file; the files named
/// <see cref="BundleNames.INDEX_FILE"/>, <see cref="BundleNames.LICENSE_FILE"/> and <see cref="BundleNames.VERSION_FILE"/>
/// are known by name; every other entry, and every directory, is ignored. The lists are in the ordinal order of the names
/// (character by character, by code unit), so the order never depends on the order in which the file system lists the
/// entries.
/// </para>
/// </remarks>
internal sealed class SourceDirectory
{
	private SourceDirectory(
		string location,
		IReadOnlyList<string> templateFiles,
		IReadOnlyList<string> ignoredEntries,
		bool hasIndex,
		bool hasLicense)
	{
		Location = location;
		TemplateFiles = templateFiles;
		IgnoredEntries = ignoredEntries;
		HasIndex = hasIndex;
		HasLicense = hasLicense;
	}

	/// <summary>
	/// Gets the path of the directory, as it was given.
	/// </summary>
	internal string Location { get; }

	/// <summary>
	/// Gets the names of the template files, extension included, in ordinal order.
	/// </summary>
	internal IReadOnlyList<string> TemplateFiles { get; }

	/// <summary>
	/// Gets the names of the ignored entries (files of any other name, and directories), in ordinal order.
	/// </summary>
	internal IReadOnlyList<string> IgnoredEntries { get; }

	/// <summary>
	/// Gets a value indicating whether the directory holds a file named <c>index</c>.
	/// </summary>
	internal bool HasIndex { get; }

	/// <summary>
	/// Gets a value indicating whether the directory holds a file named <c>LICENSE</c>.
	/// </summary>
	internal bool HasLicense { get; }

	/// <summary>
	/// Lists and classifies the entries of a directory.
	/// </summary>
	/// <param name="location">The path of the directory, which exists.</param>
	/// <param name="directory">The classified entries when the directory could be listed; otherwise <see langword="null"/>.</param>
	/// <param name="error">A one-line reason when it could not be listed; otherwise <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when the directory could be listed.</returns>
	internal static bool TryScan(
		string location,
		[NotNullWhen(true)] out SourceDirectory? directory,
		[NotNullWhen(false)] out string? error)
	{
		ArgumentNullException.ThrowIfNull(location);

		List<string> templateFiles = [];
		List<string> ignoredEntries = [];
		bool hasIndex = false;
		bool hasLicense = false;

		EnumerationOptions options = new()
		{
			AttributesToSkip = FileAttributes.None,
			IgnoreInaccessible = false,
			MatchType = MatchType.Simple,
			RecurseSubdirectories = false,
		};

		try
		{
			DirectoryInfo info = new(location);
			foreach (FileSystemInfo entry in info.EnumerateFileSystemInfos("*", options))
			{
				string name = entry.Name;
				if (entry is DirectoryInfo)
				{
					ignoredEntries.Add(name);
				}
				else if (string.Equals(name, BundleNames.INDEX_FILE, StringComparison.Ordinal))
				{
					hasIndex = true;
				}
				else if (string.Equals(name, BundleNames.LICENSE_FILE, StringComparison.Ordinal))
				{
					hasLicense = true;
				}
				else if (string.Equals(name, BundleNames.VERSION_FILE, StringComparison.Ordinal))
				{
					continue;
				}
				else if (name.EndsWith(BundleNames.SOURCE_EXTENSION, StringComparison.Ordinal))
				{
					templateFiles.Add(name);
				}
				else
				{
					ignoredEntries.Add(name);
				}
			}
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			directory = null;
			error = "cannot list the source directory '" + location + "': " + ex.Message;
			return false;
		}

		templateFiles.Sort(StringComparer.Ordinal);
		ignoredEntries.Sort(StringComparer.Ordinal);

		directory = new SourceDirectory(location, templateFiles, ignoredEntries, hasIndex, hasLicense);
		error = null;
		return true;
	}
}
