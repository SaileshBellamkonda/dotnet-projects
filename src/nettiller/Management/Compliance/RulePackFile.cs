// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// Opens a rule file below its root.
/// </summary>
/// <remarks>
/// Every link on the way is resolved, and the file must lie strictly below the resolved root. This is a check followed by an open, so only trusted principals may
/// write the root.
/// </remarks>
internal static class RulePackFile
{
	private const int MAX_LINK_HOPS = 32;

	// Fixed: the reason of a failure and the path would tell a caller what exists on the host.
	private const string UNAVAILABLE_MESSAGE = "The rule pack file cannot be read: it is outside its root, is not a file or cannot be opened.";

	/// <summary>Gets the failure of a file that cannot be used.</summary>
	internal static IOException Unavailable() => new(UNAVAILABLE_MESSAGE);

	/// <summary>Opens a file for reading.</summary>
	/// <param name="rootDirectory">The absolute path of the directory the file must lie in.</param>
	/// <param name="fileName">The path of the file, relative to <paramref name="rootDirectory"/>.</param>
	/// <returns>The open file.</returns>
	/// <exception cref="IOException">The file is outside the root, is not a file or cannot be opened; the message is fixed text.</exception>
	internal static FileStream Open(string rootDirectory, string fileName)
	{
		try
		{
			if (Resolve(rootDirectory, fileName) is { } path)
			{
				return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
			}
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
		{
			// Left out on purpose, see UNAVAILABLE_MESSAGE.
		}

		throw Unavailable();
	}

	private static string? Resolve(string rootDirectory, string fileName)
	{
		// A rooted name covers drive, UNC and device forms; a colon on Windows names a drive or an alternate data stream.
		if (fileName.Contains('\0', StringComparison.Ordinal)
			|| Path.IsPathRooted(fileName)
			|| (OperatingSystem.IsWindows() && fileName.Contains(':', StringComparison.Ordinal))
			|| fileName.Split('/', '\\').Contains("..", StringComparer.Ordinal))
		{
			return null;
		}

		if (Canonicalize(Path.GetFullPath(rootDirectory), 0) is not { } root || !Directory.Exists(root))
		{
			return null;
		}

		string prefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
		return Canonicalize(Path.Combine(root, fileName), 0) is { } target
			&& target.StartsWith(prefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)
			&& File.Exists(target)
				? target
				: null;
	}

	// Resolves every link on the way, so that the place a path leads to can be compared with the root. Null for too many links or one that cannot be followed.
	private static string? Canonicalize(string fullPath, int hops)
	{
		if (hops > MAX_LINK_HOPS)
		{
			return null;
		}

		string current = Path.GetPathRoot(fullPath) ?? string.Empty;
		foreach (string part in fullPath[current.Length..].Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
		{
			string next = Path.Combine(current, part);
			FileSystemInfo info = Directory.Exists(next) ? new DirectoryInfo(next) : new FileInfo(next);
			if (info.LinkTarget is not null)
			{
				if (info.ResolveLinkTarget(returnFinalTarget: true) is not { } target || Canonicalize(target.FullName, hops + 1) is not { } resolved)
				{
					return null;
				}

				next = resolved;
			}

			current = next;
		}

		return current;
	}
}
