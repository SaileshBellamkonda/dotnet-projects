// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Ssh.Internal;

/// <summary>
/// Confines an SFTP transfer's <c>LocalPath</c> to <see cref="SshOptions.AllowedLocalRoots"/> before any
/// connection is opened.
/// </summary>
/// <remarks>
/// <see cref="SftpUploadRequestV1.LocalPath"/>/<see cref="SftpDownloadRequestV1.LocalPath"/> are activity input,
/// which can originate from an orchestration start payload. This type is the sole gate that stands between that caller-chosen
/// string and the worker's filesystem — see <see cref="SshOptions.AllowedLocalRoots"/> for the policy and its
/// stated limits (a check-then-open race and pre-existing hard links are out of scope for a path check alone).
/// </remarks>
internal static class SftpLocalPathPolicy
{
	/// <summary>The deepest symlink chain this policy follows before giving up rather than looping forever.</summary>
	private const int MAX_LINK_DEPTH = 40;

	/// <summary>
	/// Path directories are case-insensitive on Windows and case-sensitive everywhere else this provider targets.
	/// </summary>
	private static readonly StringComparison _pathComparison =
		OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

	/// <summary>Resolves and validates a caller-supplied local path against the configured allowed roots.</summary>
	/// <param name="localPath">The caller-supplied path, exactly as it appeared on the activity request.</param>
	/// <param name="allowedRoots"><see cref="SshOptions.AllowedLocalRoots"/>.</param>
	/// <returns>The canonical, symlink-resolved path a transfer may safely open.</returns>
	/// <exception cref="DurableTaskFailureException">
	/// <paramref name="allowedRoots"/> is empty; <paramref name="localPath"/> is not fully qualified; it does not
	/// resolve inside any configured root; or it resolves, directly or through a chain of symlinks, to a location
	/// outside every configured root.
	/// </exception>
	public static string ResolveAllowedLocalPath(string localPath, IList<string> allowedRoots)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(localPath);
		ArgumentNullException.ThrowIfNull(allowedRoots);

		if (allowedRoots.Count == 0)
		{
			throw Rejected(localPath, "no SshOptions.AllowedLocalRoots are configured, so every LocalPath is rejected");
		}

		if (!Path.IsPathFullyQualified(localPath))
		{
			throw Rejected(localPath, "it is not an absolute path");
		}

		return ResolveWithinRoots(Path.GetFullPath(localPath), allowedRoots, depth: 0, originalPath: localPath);
	}

	/// <summary>
	/// Confirms <paramref name="canonicalPath"/> falls under one of <paramref name="allowedRoots"/>, then walks
	/// every path segment strictly below that root looking for a reparse point, following (and re-validating) one
	/// if found.
	/// </summary>
	private static string ResolveWithinRoots(string canonicalPath, IList<string> allowedRoots, int depth, string originalPath)
	{
		if (depth > MAX_LINK_DEPTH)
		{
			throw Rejected(originalPath, "it resolves through too many nested symlinks");
		}

		string? matchedRoot = FindContainingRoot(canonicalPath, allowedRoots);
		if (matchedRoot is null)
		{
			throw Rejected(originalPath, "it does not resolve inside any configured SshOptions.AllowedLocalRoots");
		}

		// The root itself is trusted and never resolved or re-checked; only what the caller appended below it is
		// walked segment by segment.
		string relativeToRoot = Path.GetRelativePath(matchedRoot, canonicalPath);
		string current = matchedRoot;
		foreach (string segment in relativeToRoot.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
		{
			current = Path.Combine(current, segment);

			FileAttributes attributes;
			try
			{
				// Deliberately File.GetAttributes rather than File.Exists/Directory.Exists: those resolve through
				// a symlink to ask whether the TARGET exists, which is false for a dangling link and would make
				// this walk silently stop checking right where the escape is -- a symlink component must be
				// caught whether or not what it points to currently exists.
				attributes = File.GetAttributes(current);
			}
			catch (IOException)
			{
				// Nothing exists at this depth, dangling or otherwise, so nothing further down the path can
				// exist either -- there is nothing left below this point for a transfer to reach.
				break;
			}
			catch (UnauthorizedAccessException)
			{
				break;
			}

			if ((attributes & FileAttributes.ReparsePoint) == 0)
			{
				continue;
			}

			FileSystemInfo linkSource = (attributes & FileAttributes.Directory) != 0
				? new DirectoryInfo(current)
				: new FileInfo(current);
			FileSystemInfo? linkTarget = linkSource.ResolveLinkTarget(returnFinalTarget: false);
			if (linkTarget is null)
			{
				// A reparse point .NET does not recognize as a resolvable symlink (a mount point, a junction on
				// an unsupported filesystem, ...). Refuse rather than guess at what it might lead to.
				throw Rejected(originalPath, $"'{current}' is a reparse point this provider cannot resolve");
			}

			string remainderBelowLink = Path.GetRelativePath(current, canonicalPath);
			string retargeted = remainderBelowLink == "." ? linkTarget.FullName : Path.Combine(linkTarget.FullName, remainderBelowLink);
			return ResolveWithinRoots(Path.GetFullPath(retargeted), allowedRoots, depth + 1, originalPath);
		}

		return canonicalPath;
	}

	/// <summary>Finds the configured root <paramref name="canonicalPath"/> falls under, if any.</summary>
	/// <returns>The matching root, canonicalized and with no trailing separator; otherwise <see langword="null"/>.</returns>
	/// <remarks>
	/// A plain <c>StartsWith</c> against the root alone would let <c>/data/allowed-other/file</c> match a root of
	/// <c>/data/allowed</c> — the comparison is against the root plus a trailing separator (or the root exactly)
	/// specifically to reject a sibling that merely shares the root's name as a prefix.
	/// </remarks>
	private static string? FindContainingRoot(string canonicalPath, IList<string> allowedRoots)
	{
		foreach (string root in allowedRoots)
		{
			string normalizedRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
			if (canonicalPath.Equals(normalizedRoot, _pathComparison)
				|| canonicalPath.StartsWith(normalizedRoot + Path.DirectorySeparatorChar, _pathComparison))
			{
				return normalizedRoot;
			}
		}

		return null;
	}

	private static DurableTaskFailureException Rejected(string localPath, string reason)
		=> new($"LocalPath '{localPath}' is not allowed: {reason}.");
}
