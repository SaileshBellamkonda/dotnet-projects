// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.AgentDotNet.Settings;

/// <summary>
/// Resolves paths and checks that they stay inside a workspace.
/// </summary>
/// <remarks>
/// Use the returned path for file access, not the given one: .NET applies <c>..</c> to a given path before it follows
/// links.
/// </remarks>
public static class WorkspacePath
{
	private const int MAX_LINKS = 40;

	private static readonly char[] _separators = [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar];

	/// <summary>
	/// Gets the full path of a path, with every link followed and every <c>.</c> and <c>..</c> segment applied.
	/// </summary>
	/// <param name="path">The path, full or relative to <paramref name="basePath"/>. It does not have to exist.</param>
	/// <param name="basePath">The full path of the folder that a relative <paramref name="path"/> starts at.</param>
	/// <returns>The resolved full path.</returns>
	/// <exception cref="ArgumentException">Thrown when a path is blank or <paramref name="basePath"/> is not a full path.</exception>
	/// <exception cref="IOException">Thrown when the links form a cycle or cannot be read.</exception>
	/// <exception cref="UnauthorizedAccessException">Thrown when a link may not be read.</exception>
	public static string Resolve(string path, string basePath)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		ArgumentException.ThrowIfNullOrWhiteSpace(basePath);
		if (!Path.IsPathFullyQualified(basePath))
		{
			throw new ArgumentException("The base path must be a full path.", nameof(basePath));
		}

		int links = 0;
		return Follow(path, basePath, ref links);
	}

	/// <summary>
	/// Resolves a path and determines whether it is the workspace root or lies below it.
	/// </summary>
	/// <param name="root">The full path of the workspace root.</param>
	/// <param name="path">The path, full or relative to <paramref name="root"/>.</param>
	/// <param name="fullPath">The resolved path when it is inside the workspace, otherwise <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when the resolved path is inside the workspace; otherwise <see langword="false"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when a path is blank or <paramref name="root"/> is not a full path.</exception>
	/// <exception cref="IOException">Thrown when the links form a cycle or cannot be read.</exception>
	/// <exception cref="UnauthorizedAccessException">Thrown when a link may not be read.</exception>
	public static bool TryResolveWithin(string root, string path, [NotNullWhen(true)] out string? fullPath)
	{
		string fullRoot = Resolve(root, root);
		string candidate = Resolve(path, fullRoot);
		StringComparison comparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
			? StringComparison.OrdinalIgnoreCase
			: StringComparison.Ordinal;
		string prefix = Path.EndsInDirectorySeparator(fullRoot) ? fullRoot : fullRoot + Path.DirectorySeparatorChar;

		bool within = candidate.Equals(fullRoot, comparison) || candidate.StartsWith(prefix, comparison);
		fullPath = within ? candidate : null;
		return within;
	}

	private static string Follow(string path, string basePath, ref int links)
	{
		// Not Path.GetFullPath: it would apply ".." before the link in front of it is followed.
		string combined = Path.IsPathRooted(path) && !Path.IsPathFullyQualified(path)
			? Path.GetFullPath(path, basePath)
			: Path.Combine(basePath, path);
		string current = Path.GetPathRoot(combined)!;

		foreach (string segment in combined[current.Length..].Split(_separators, StringSplitOptions.RemoveEmptyEntries))
		{
			if (segment == ".")
			{
				continue;
			}

			if (segment == "..")
			{
				current = Path.GetDirectoryName(current) ?? current;
				continue;
			}

			string next = Path.Join(current, segment);
			FileSystemInfo entry = Directory.Exists(next) ? new DirectoryInfo(next) : new FileInfo(next);
			if (entry.LinkTarget is not string target)
			{
				current = next;
				continue;
			}

			if (++links > MAX_LINKS)
			{
				throw new IOException($"Too many links in '{combined}'.");
			}

			current = Follow(target, current, ref links);
		}

		return current;
	}
}
