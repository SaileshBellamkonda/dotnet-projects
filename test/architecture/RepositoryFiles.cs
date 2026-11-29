// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Reads the repository tree for the source-scan rules: the list of tracked files below a folder, UTF-8 text reads and
/// repository-relative paths.
/// </summary>
/// <remarks>
/// <para>
/// The file list comes from <c>git ls-files</c> run in the repository root and never from a walk of the disk. A disk walk
/// from the root would also see build output, tool state and every other checkout that lives inside the repository folder,
/// so a violation in an unrelated checkout could fail a scan, or a clean one could hide a real violation. A tracked file
/// that is missing from the working tree is skipped, and a file that is not tracked (new and not yet added) is not listed,
/// so the scans judge what the repository contains, which is what the build pipeline checks out.
/// </para>
/// <para>
/// As a second guard, any path that passes through a directory named <c>.claude</c>, <c>bin</c>, <c>obj</c>,
/// <c>TestResults</c>, <c>node_modules</c>, <c>.vs</c> or <c>.git</c> is dropped, even when git lists it. Nothing here
/// caches: every call asks git again, so a rule always sees the tree as it is at that moment and no state leaks between
/// tests. The repository root is located by <see cref="ProjectReferenceGraph"/>, by walking up from the test output
/// directory to the solution file, so the result does not depend on the working directory.
/// </para>
/// </remarks>
internal static class RepositoryFiles
{
	/// <summary>
	/// The directory names that never hold scanned source: tool state, build output, test results and package folders.
	/// </summary>
	private static readonly FrozenSet<string> _excludedDirectories =
		FrozenSet.Create(StringComparer.OrdinalIgnoreCase, ".claude", "bin", "obj", "TestResults", "node_modules", ".vs", ".git");

	/// <summary>
	/// Lists the tracked files below a repository-relative folder, in ordinal order.
	/// </summary>
	/// <param name="repositoryRoot">The absolute path of the repository root.</param>
	/// <param name="relativeFolder">The folder below the root, using forward slashes. It is matched literally, as a directory.</param>
	/// <returns>
	/// The repository-relative paths with forward slashes; empty when the folder does not exist or holds no tracked file.
	/// </returns>
	/// <exception cref="InvalidOperationException">git exited with a non-zero code, for example when the root is not a repository.</exception>
	public static IReadOnlyList<string> Enumerate(string repositoryRoot, string relativeFolder)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);
		ArgumentException.ThrowIfNullOrWhiteSpace(relativeFolder);

		string folder = relativeFolder.Replace('\\', '/').Trim('/');
		string output = CommittedReferenceRules.RunGit(repositoryRoot, "--literal-pathspecs", "ls-files", "-z", "--", folder);

		return
		[
			.. output
				.Split('\0', StringSplitOptions.RemoveEmptyEntries)
				.Where(path => !IsInExcludedDirectory(path) && File.Exists(ToFullPath(repositoryRoot, path)))
				.Distinct(StringComparer.Ordinal)
				.Order(StringComparer.Ordinal)
		];
	}

	/// <summary>
	/// Reads a file as UTF-8 text, tolerating a byte-order mark and invalid sequences.
	/// </summary>
	/// <param name="repositoryRoot">The absolute path of the repository root.</param>
	/// <param name="relativePath">The repository-relative path.</param>
	/// <returns>The text, or <see langword="null"/> when the file is binary (it holds a NUL byte in its first 4096 bytes).</returns>
	public static string? ReadText(string repositoryRoot, string relativePath)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);
		ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);

		byte[] bytes = File.ReadAllBytes(ToFullPath(repositoryRoot, relativePath));

		if (bytes.AsSpan(0, Math.Min(bytes.Length, 4096)).Contains((byte)0))
		{
			return null;
		}

		string text = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false).GetString(bytes);
		return text.Length > 0 && text[0] == '\uFEFF' ? text[1..] : text;
	}

	/// <summary>
	/// Reports whether a repository-relative path passes through a directory that never holds scanned source.
	/// </summary>
	/// <param name="relativePath">The repository-relative path with forward slashes.</param>
	/// <returns><see langword="true"/> when a directory segment of the path is in the excluded set; the file name is not examined.</returns>
	private static bool IsInExcludedDirectory(string relativePath)
	{
		string[] segments = relativePath.Split('/');

		return segments.Take(segments.Length - 1).Any(_excludedDirectories.Contains);
	}

	/// <summary>
	/// Converts a repository-relative path with forward slashes into an absolute path of the current platform.
	/// </summary>
	/// <param name="repositoryRoot">The absolute path of the repository root.</param>
	/// <param name="relativePath">The repository-relative path.</param>
	/// <returns>The absolute path.</returns>
	private static string ToFullPath(string repositoryRoot, string relativePath) =>
		Path.Combine(repositoryRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
}
