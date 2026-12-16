// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// Confines local file paths of a transfer to <see cref="NetTillerOptions.FileTransferRoot"/>.
/// </summary>
/// <remarks>
/// <para>
/// A transfer request can come from a workflow input, so a local path is untrusted. The guard rejects null bytes, UNC and
/// device paths, <c>..</c> segments, drive-relative paths, alternate data streams and, on Windows, reserved device names
/// such as <c>NUL</c> or <c>COM1</c> in any segment; canonicalizes the root and the
/// target by resolving every existing symbolic link and junction along the path; and requires the canonical target to be
/// strictly below the canonical root (compared with a trailing separator, so <c>/data/root-evil</c> is not inside
/// <c>/data/root</c>; case-insensitive on Windows only). A null root refuses every local-path transfer.
/// </para>
/// <para>
/// A path that goes through too many links is refused. Windows resolves a chain of links in one call, so there the guard
/// counts the chain as one link and the limit of the operating system bounds its length.
/// </para>
/// <para>
/// This is a check-then-use guard: it cannot stop another process from swapping a directory for a link between the check
/// and the open, and it does not detect hard links. Keep the transfer root on a directory that only trusted principals
/// can write. Failures are <see cref="DeviceFileTransferException"/> with fixed messages that do not echo the path.
/// </para>
/// </remarks>
internal static class LocalPathGuard
{
	private const int MAX_LINK_HOPS = 32;

	private static readonly char[] _separators = ['/', '\\'];

	private static readonly HashSet<string> _deviceNames = new(StringComparer.OrdinalIgnoreCase)
	{
		"CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
		"COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
		"LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",

		// Windows reads the superscript digits one, two and three as digits of a port number.
		"COM\u00b9", "COM\u00b2", "COM\u00b3", "LPT\u00b9", "LPT\u00b2", "LPT\u00b3",
	};

	private static readonly char[] _pathSeparators = OperatingSystem.IsWindows() ? ['/', '\\'] : ['/'];

	private static StringComparison PathComparison => OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

	/// <summary>Resolves the local source of an upload: an existing regular file below the root.</summary>
	/// <param name="root">The configured transfer root, or <see langword="null"/> when local paths are disabled.</param>
	/// <param name="localPath">The path relative to the root (or absolute and inside it).</param>
	/// <returns>The canonical full path of the file.</returns>
	/// <exception cref="DeviceFileTransferException">Thrown when local paths are disabled, the path escapes the root, or the file does not exist.</exception>
	internal static string ResolveSourceFile(string? root, string localPath)
	{
		string target = ResolveInsideRoot(root, localPath);
		if (Directory.Exists(target))
		{
			throw new DeviceFileTransferException("The local path is a directory, not a file.");
		}

		return File.Exists(target) ? target : throw new DeviceFileTransferException("The local file was not found.");
	}

	/// <summary>Resolves the local destination of a download: a path below the root whose directory exists.</summary>
	/// <param name="root">The configured transfer root, or <see langword="null"/> when local paths are disabled.</param>
	/// <param name="localPath">The path relative to the root (or absolute and inside it).</param>
	/// <returns>The canonical full path and whether a file already exists there.</returns>
	/// <exception cref="DeviceFileTransferException">Thrown when local paths are disabled, the path escapes the root, it is a directory, or its directory does not exist.</exception>
	internal static LocalFileTarget ResolveDestinationFile(string? root, string localPath)
	{
		string target = ResolveInsideRoot(root, localPath);
		if (Directory.Exists(target))
		{
			throw new DeviceFileTransferException("The local path is a directory, not a file.");
		}

		string? directory = Path.GetDirectoryName(target);
		if (directory is null || !Directory.Exists(directory))
		{
			throw new DeviceFileTransferException("The local destination directory does not exist.");
		}

		return new LocalFileTarget(target, File.Exists(target));
	}

	/// <summary>Resolves a path against the root and proves that it stays inside.</summary>
	/// <param name="root">The configured transfer root, or <see langword="null"/> when local paths are disabled.</param>
	/// <param name="localPath">The path relative to the root (or absolute and inside it).</param>
	/// <returns>The canonical full path, strictly below the canonical root.</returns>
	/// <exception cref="DeviceFileTransferException">Thrown when local paths are disabled or the path is not allowed.</exception>
	internal static string ResolveInsideRoot(string? root, string localPath)
	{
		ArgumentNullException.ThrowIfNull(localPath);

		if (string.IsNullOrWhiteSpace(root))
		{
			throw new DeviceFileTransferException("Local-path transfers are disabled because no file transfer root is configured.");
		}

		if (string.IsNullOrWhiteSpace(localPath))
		{
			throw new DeviceFileTransferException("The local path is empty.");
		}

		RejectUnsafeSyntax(localPath);

		string canonicalRoot = CanonicalRoot(root);
		string combined = Path.GetFullPath(localPath, canonicalRoot);
		string canonicalTarget = Canonicalize(combined);
		if (!IsStrictlyBelow(canonicalRoot, canonicalTarget))
		{
			throw new DeviceFileTransferException("The local path is outside the file transfer root.");
		}

		return canonicalTarget;
	}

	/// <summary>Canonicalizes the configured root.</summary>
	/// <param name="root">The configured root.</param>
	/// <returns>The canonical absolute path of the root, without a trailing separator (except for a file system root).</returns>
	/// <exception cref="DeviceFileTransferException">Thrown when the root is not an absolute path or does not exist.</exception>
	internal static string CanonicalRoot(string root)
	{
		ArgumentNullException.ThrowIfNull(root);

		if (root.Contains('\0', StringComparison.Ordinal) || !Path.IsPathFullyQualified(root))
		{
			throw new DeviceFileTransferException("The file transfer root must be an absolute path.");
		}

		string canonical = Canonicalize(Path.GetFullPath(root));
		return Directory.Exists(canonical)
			? TrimTrailingSeparator(canonical)
			: throw new DeviceFileTransferException("The file transfer root does not exist.");
	}

	private static void RejectUnsafeSyntax(string localPath)
	{
		if (localPath.Contains('\0', StringComparison.Ordinal))
		{
			throw new DeviceFileTransferException("The local path contains a null character.");
		}

		if (localPath.StartsWith("\\\\", StringComparison.Ordinal) || localPath.StartsWith("//", StringComparison.Ordinal))
		{
			throw new DeviceFileTransferException("UNC and device paths are not allowed.");
		}

		foreach (string segment in localPath.Split(_separators))
		{
			if (segment is "..")
			{
				throw new DeviceFileTransferException("The local path must not contain '..' segments.");
			}
		}

		if (OperatingSystem.IsWindows())
		{
			// Drive-relative ('C:foo'), root-relative ('\foo'), alternate data stream ('file:stream') and device name ('NUL') forms.
			bool fullyQualified = Path.IsPathFullyQualified(localPath);
			bool rootRelative = localPath.StartsWith('\\') || localPath.StartsWith('/');
			if ((Path.IsPathRooted(localPath) && !fullyQualified) || rootRelative || HasDisallowedColon(localPath, fullyQualified) || HasReservedDeviceName(localPath))
			{
				throw new DeviceFileTransferException("The local path form is not allowed.");
			}
		}
	}

	/// <summary>Judges the colons of a Windows path: only the colon after the drive letter of a fully qualified path is allowed, so no segment can name an alternate data stream.</summary>
	/// <param name="localPath">The path.</param>
	/// <param name="fullyQualified">Whether the path is fully qualified.</param>
	/// <returns><see langword="true"/> when the path holds a colon that is not allowed.</returns>
	internal static bool HasDisallowedColon(string localPath, bool fullyQualified)
	{
		ArgumentNullException.ThrowIfNull(localPath);

		return localPath.Contains(':', StringComparison.Ordinal) && !(fullyQualified && localPath.LastIndexOf(':') == 1);
	}

	/// <summary>Looks for a Windows reserved device name in any segment of a path.</summary>
	/// <param name="localPath">The path, with either separator.</param>
	/// <returns><see langword="true"/> when a segment is a device name, whatever its case, extension, trailing dots or trailing spaces.</returns>
	internal static bool HasReservedDeviceName(string localPath)
	{
		ArgumentNullException.ThrowIfNull(localPath);

		foreach (string segment in localPath.Split(_separators))
		{
			// Windows opens the device for 'NUL', 'nul.txt', 'NUL .txt' and 'NUL.' alike: what is before the first dot, without trailing spaces, decides.
			int dot = segment.IndexOf('.', StringComparison.Ordinal);
			string stem = (dot < 0 ? segment : segment[..dot]).TrimEnd(' ');
			if (_deviceNames.Contains(stem))
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>Resolves symbolic links and junctions along an absolute path; the components that do not exist yet are appended unchanged.</summary>
	private static string Canonicalize(string fullPath, int hops = 0)
	{
		if (hops > MAX_LINK_HOPS)
		{
			throw new DeviceFileTransferException("The local path contains too many links.");
		}

		string root = Path.GetPathRoot(fullPath) ?? string.Empty;
		string[] parts = fullPath[root.Length..].Split(_pathSeparators, StringSplitOptions.RemoveEmptyEntries);
		string current = root;
		for (int i = 0; i < parts.Length; i++)
		{
			string next = Path.Combine(current, parts[i]);
			FileSystemInfo? info = Directory.Exists(next) ? new DirectoryInfo(next) : File.Exists(next) ? new FileInfo(next) : null;
			if (info is null)
			{
				// Nothing exists from here on, so no component can be a link.
				for (int j = i; j < parts.Length; j++)
				{
					current = Path.Combine(current, parts[j]);
				}

				return current;
			}

			if (info.LinkTarget is not null)
			{
				FileSystemInfo? target = info.ResolveLinkTarget(returnFinalTarget: true)
					?? throw new DeviceFileTransferException("The local path contains a link that cannot be resolved.");
				next = Canonicalize(target.FullName, hops + 1);
			}

			current = next;
		}

		return current;
	}

	private static bool IsStrictlyBelow(string canonicalRoot, string canonicalTarget)
	{
		string prefix = canonicalRoot.EndsWith(Path.DirectorySeparatorChar) || canonicalRoot.EndsWith(Path.AltDirectorySeparatorChar)
			? canonicalRoot
			: canonicalRoot + Path.DirectorySeparatorChar;
		return canonicalTarget.Length > prefix.Length && canonicalTarget.StartsWith(prefix, PathComparison);
	}

	private static string TrimTrailingSeparator(string path)
	{
		string? root = Path.GetPathRoot(path);
		return path.Length > (root?.Length ?? 0) ? path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) : path;
	}
}
