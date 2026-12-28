// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Utils.Files;

/// <summary>Confines a path that comes from input to a set of configured directories.</summary>
/// <remarks>
/// <para>
/// A path is made canonical, has to lie below a configured root, and every link below that root is followed and checked
/// again. A root itself is trusted and not resolved. Use the returned path, not the one that was given.
/// </para>
/// <para>
/// This is a check of a path, not a sandbox. A link that another process creates between the check and the use, and a hard
/// link that already lies inside a root, get past it. Both need write access to a directory that is trusted already.
/// </para>
/// <para>
/// Windows: <see cref="Path.GetFullPath(string)"/> expands the 8.3 names of what exists, so a short name does not get past
/// a read-only root. It leaves a path with the <c>\\?\</c> prefix as it is, so configure no root in that form.
/// </para>
/// <para>
/// The path itself is judged, not what lies below it: a caller that removes or moves a directory has to check that no
/// read-only directory is inside it.
/// </para>
/// </remarks>
public sealed class ConfinedPathResolver
{
	/// <summary>The most links followed for one path, so that a loop of links ends.</summary>
	private const int MAX_LINK_DEPTH = 40;

	/// <summary>How a path is compared with the roots to admit it.</summary>
	private static readonly StringComparison _admittingComparison =
		OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

	private readonly string[] _allowedRoots;
	private readonly string[] _readOnlyRoots;

	/// <summary>Initializes a new instance of the <see cref="ConfinedPathResolver"/> class.</summary>
	/// <param name="allowedRoots">The directories that may be read and written.</param>
	/// <param name="readOnlyRoots">The directories that may be read only.</param>
	/// <remarks>
	/// The roots are copied. With no root at all, every path is refused. A read-only root wins over an allowed root, whichever
	/// of the two contains the other.
	/// </remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="allowedRoots"/> or a root is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when a root is empty or white space.</exception>
	public ConfinedPathResolver(IEnumerable<string> allowedRoots, IEnumerable<string>? readOnlyRoots = null)
	{
		ArgumentNullException.ThrowIfNull(allowedRoots);

		_allowedRoots = Canonicalize(allowedRoots);
		_readOnlyRoots = Canonicalize(readOnlyRoots ?? []);
	}

	/// <summary>Resolves a path and checks that the resolved location is allowed for what the caller is about to do.</summary>
	/// <param name="path">The path as it came from input.</param>
	/// <param name="intent">Whether the path is to be read or written.</param>
	/// <param name="followLastSegment">
	/// Whether a link in the last segment is followed. Pass <see langword="false"/> to act on the link itself, as a delete
	/// does; a trailing separator is then removed. A read has to follow it.
	/// </param>
	/// <returns>The canonical path with every followed link replaced by its target.</returns>
	/// <exception cref="ConfinedPathException">Thrown when the path is refused; its reason says why.</exception>
	/// <exception cref="ArgumentException">
	/// Thrown when <paramref name="path"/> is empty, white space or holds a null character, or when a read is asked to leave
	/// the last link unfollowed.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="intent"/> is not a defined value.</exception>
	public string Resolve(string path, ConfinedPathIntent intent, bool followLastSegment = true)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		if (intent is not (ConfinedPathIntent.Read or ConfinedPathIntent.Write))
		{
			throw new ArgumentOutOfRangeException(nameof(intent), intent, "The intent is not a defined value.");
		}

		// The target of an unfollowed link is not checked, and reading the returned path would follow it.
		if (!followLastSegment && intent == ConfinedPathIntent.Read)
		{
			throw new ArgumentException("A read follows the last link; only a write may leave it unfollowed.", nameof(followLastSegment));
		}

		if (_allowedRoots.Length == 0 && _readOnlyRoots.Length == 0)
		{
			throw new ConfinedPathException(ConfinedPathReason.NoRoots, path);
		}

		if (!Path.IsPathFullyQualified(path))
		{
			throw new ConfinedPathException(ConfinedPathReason.NotAbsolute, path);
		}

		string resolved = FollowLinks(Path.GetFullPath(path), followLastSegment);

		if (intent == ConfinedPathIntent.Write
			&& (IsReadOnly(resolved, followLastSegment) || FindOutermostRoot(resolved, _allowedRoots) is null))
		{
			throw new ConfinedPathException(ConfinedPathReason.ReadOnlyRoot, resolved);
		}

		return resolved;
	}

	/// <summary>Gets whether a path is one of the configured roots itself.</summary>
	/// <param name="path">A path that <see cref="Resolve"/> returned.</param>
	/// <returns><see langword="true"/> when the path names a root, ignoring case and Unicode form.</returns>
	/// <remarks>
	/// The directory that holds a root is outside it, so a caller that creates, replaces or removes something beside the path
	/// has to refuse a root.
	/// </remarks>
	/// <exception cref="ArgumentException">Thrown when <paramref name="path"/> is empty or white space.</exception>
	public bool IsRoot(string path)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);

		string named = Composed(Path.TrimEndingDirectorySeparator(path));
		return _allowedRoots.Concat(_readOnlyRoots).Any(root => string.Equals(Composed(root), named, StringComparison.OrdinalIgnoreCase));
	}

	private static string[] Canonicalize(IEnumerable<string> roots)
	{
		List<string> canonical = [];
		foreach (string root in roots)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(root, nameof(roots));
			canonical.Add(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)));
		}

		return [.. canonical];
	}

	// The separator check keeps "/data/allowed-other" out of a root of "/data/allowed".
	private static bool IsWithin(string path, string root, StringComparison comparison)
		=> path.StartsWith(root, comparison)
			&& (path.Length == root.Length || Path.EndsInDirectorySeparator(root) || path[root.Length] == Path.DirectorySeparatorChar);

	// The outermost root, so that the most segments are checked, whatever order the roots are configured in.
	private static string? FindOutermostRoot(string path, IEnumerable<string> roots)
		=> roots.Where(root => IsWithin(path, root, _admittingComparison)).MinBy(static root => root.Length);

	/// <summary>Finds the first link below <paramref name="basePath"/> on the way to <paramref name="path"/>.</summary>
	/// <returns>
	/// <see langword="null"/> when there is none; otherwise the link, and the path with the link replaced by its target, which
	/// is <see langword="null"/> when the target cannot be read.
	/// </returns>
	private static (string Link, string? Retargeted)? FindLink(string basePath, string path, bool followLastSegment)
	{
		string[] segments = path[basePath.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
		int count = followLastSegment ? segments.Length : segments.Length - 1;
		string current = basePath;
		for (int index = 0; index < count; index++)
		{
			current = Path.Join(current, segments[index]);

			FileAttributes attributes;
			try
			{
				// Not File.Exists: that asks about the target of a link and so misses a link that leads nowhere.
				attributes = File.GetAttributes(current);
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				// Nothing can be reached here, so nothing below it can be either.
				return null;
			}

			if ((attributes & FileAttributes.ReparsePoint) == 0)
			{
				continue;
			}

			string? target = ReadLinkTarget(current, attributes);
			return target is null
				? (current, null)
				: (current, Path.GetFullPath(Path.Join(target, path[current.Length..])));
		}

		return null;
	}

	private static string? ReadLinkTarget(string link, FileAttributes attributes)
	{
		FileSystemInfo source = (attributes & FileAttributes.Directory) != 0 ? new DirectoryInfo(link) : new FileInfo(link);
		try
		{
			return source.ResolveLinkTarget(returnFinalTarget: false)?.FullName;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return null;
		}
	}

	/// <summary>Follows the links of a whole path, also those above a root, to compare the places two paths lead to.</summary>
	private static string ResolvePhysical(string path, bool followLastSegment)
	{
		string current = path;
		for (int depth = 0; depth < MAX_LINK_DEPTH; depth++)
		{
			if (FindLink(Path.GetPathRoot(current)!, current, followLastSegment) is not (_, { } retargeted))
			{
				break;
			}

			current = retargeted;
		}

		return current;
	}

	private string FollowLinks(string path, bool followLastSegment)
	{
		// The operating system follows "link/", so an unfollowed link loses its trailing separator.
		string current = followLastSegment ? path : Path.TrimEndingDirectorySeparator(path);
		for (int depth = 0; ; depth++)
		{
			string root = FindOutermostRoot(current, _allowedRoots.Concat(_readOnlyRoots))
				?? throw new ConfinedPathException(ConfinedPathReason.OutsideRoots, current);

			// On Windows "directory::$INDEX_ALLOCATION" is another name for a directory and would get past a read-only root.
			if (OperatingSystem.IsWindows() && current.AsSpan(root.Length).Contains(':'))
			{
				throw new ConfinedPathException(ConfinedPathReason.OutsideRoots, current);
			}

			if (FindLink(root, current, followLastSegment) is not { } found)
			{
				return current;
			}

			string next = found.Retargeted ?? throw new ConfinedPathException(ConfinedPathReason.UnresolvableLink, found.Link);
			if (depth == MAX_LINK_DEPTH)
			{
				throw new ConfinedPathException(ConfinedPathReason.TooManyLinks, found.Link);
			}

			current = next;
		}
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

	// Ignores case and Unicode form on every platform: some file systems do, and here a wrong match only refuses a write.
	private bool IsReadOnly(string path, bool followLastSegment)
	{
		if (_readOnlyRoots.Length == 0)
		{
			return false;
		}

		string composed = Composed(path);
		if (_readOnlyRoots.Any(root => IsWithin(composed, Composed(root), StringComparison.OrdinalIgnoreCase)))
		{
			return true;
		}

		// A root, or a directory above one, may be a link, which gives the same place a second name.
		string physical = Composed(ResolvePhysical(path, followLastSegment));
		return _readOnlyRoots.Any(root => IsWithin(physical, Composed(ResolvePhysical(root, followLastSegment: true)), StringComparison.OrdinalIgnoreCase));
	}
}
