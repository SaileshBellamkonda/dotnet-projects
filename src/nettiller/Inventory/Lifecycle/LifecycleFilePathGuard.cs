// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// Confines the path of a lifecycle file to its root.
/// </summary>
/// <remarks>
/// <para>
/// The rules are those the local files of a file transfer follow in <c>NetTiller.Core</c>, whose guard is internal there: null characters, UNC and device forms, <c>..</c> segments and, on Windows, drive-relative and
/// root-relative paths, alternate data streams and reserved device names are refused; every symbolic link and junction of the root and of the file is resolved; and the file must be strictly below the canonical root.
/// </para>
/// <para>
/// This is a check followed by an open. It cannot stop another process from swapping a directory for a link in between, and it does not detect hard links, so only trusted principals may write the root.
/// </para>
/// </remarks>
internal static class LifecycleFilePathGuard
{
	// For one call, over the root and the file together. A bound on depth alone would let each target name many links that name many more.
	private const int MAX_LINKS = 64;

	private static readonly char[] _anySeparator = ['/', '\\'];

	private static readonly char[] _pathSeparators = OperatingSystem.IsWindows() ? ['/', '\\'] : ['/'];

	private static readonly HashSet<string> _deviceNames = new(StringComparer.OrdinalIgnoreCase)
	{
		"CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
		"COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
		"LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",

		// Windows reads the superscript digits one, two and three as digits of a port number.
		"COM\u00b9", "COM\u00b2", "COM\u00b3", "LPT\u00b9", "LPT\u00b2", "LPT\u00b3",
	};

	/// <summary>Resolves a file below the root.</summary>
	/// <param name="root">The absolute path of the root.</param>
	/// <param name="path">The path of the file, relative to the root or absolute and inside it.</param>
	/// <returns>The canonical path of the file, or <see langword="null"/> when the path is refused or names no file.</returns>
	/// <exception cref="IOException">A link cannot be followed.</exception>
	/// <exception cref="UnauthorizedAccessException">A link may not be read.</exception>
	internal static string? ResolveFile(string root, string path)
	{
		int linksLeft = MAX_LINKS;
		if (!HasSafeSyntax(path) || Canonicalize(Path.GetFullPath(root), ref linksLeft) is not { } canonicalRoot || !Directory.Exists(canonicalRoot))
		{
			return null;
		}

		string? target = Canonicalize(Path.GetFullPath(path, canonicalRoot), ref linksLeft);
		return target is not null && IsStrictlyBelow(canonicalRoot, target) && File.Exists(target) && !Directory.Exists(target) ? target : null;
	}

	private static bool HasSafeSyntax(string path)
	{
		if (path.Contains('\0', StringComparison.Ordinal) || path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal))
		{
			return false;
		}

		string[] segments = path.Split(_anySeparator);
		if (segments.Contains("..", StringComparer.Ordinal))
		{
			return false;
		}

		if (!OperatingSystem.IsWindows())
		{
			return true;
		}

		// Drive-relative ('C:file'), root-relative ('\file'), alternate data stream ('file:stream') and device name ('NUL.csv') forms.
		bool fullyQualified = Path.IsPathFullyQualified(path);
		bool hasStrayColon = path.Contains(':', StringComparison.Ordinal) && !(fullyQualified && path.LastIndexOf(':') == 1);
		return (fullyQualified || !Path.IsPathRooted(path)) && !hasStrayColon && !segments.Any(IsDeviceName);
	}

	/// <summary>Tests whether Windows opens a device for this segment: what is before the first dot, without trailing spaces, decides.</summary>
	private static bool IsDeviceName(string segment)
	{
		int dot = segment.IndexOf('.', StringComparison.Ordinal);
		return _deviceNames.Contains((dot < 0 ? segment : segment[..dot]).TrimEnd(' '));
	}

	/// <summary>Resolves the links along an absolute path; what does not exist is appended unchanged. <see langword="null"/> for too many links.</summary>
	private static string? Canonicalize(string fullPath, ref int linksLeft)
	{
		string current = Path.GetPathRoot(fullPath) ?? string.Empty;
		string[] parts = fullPath[current.Length..].Split(_pathSeparators, StringSplitOptions.RemoveEmptyEntries);
		for (int index = 0; index < parts.Length; index++)
		{
			string next = Path.Combine(current, parts[index]);
			FileSystemInfo? info = Directory.Exists(next) ? new DirectoryInfo(next) : File.Exists(next) ? new FileInfo(next) : null;
			if (info is null)
			{
				// Nothing exists from here on, so no component can be a link.
				return Path.Combine([current, .. parts[index..]]);
			}

			if (info.LinkTarget is not null)
			{
				if (linksLeft-- == 0 || info.ResolveLinkTarget(returnFinalTarget: true) is not { } target || Canonicalize(target.FullName, ref linksLeft) is not { } resolved)
				{
					return null;
				}

				next = resolved;
			}

			current = next;
		}

		return current;
	}

	private static bool IsStrictlyBelow(string canonicalRoot, string canonicalTarget)
	{
		string prefix = Path.EndsInDirectorySeparator(canonicalRoot) ? canonicalRoot : canonicalRoot + Path.DirectorySeparatorChar;
		return canonicalTarget.Length > prefix.Length
			&& canonicalTarget.StartsWith(prefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
	}
}
