// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Harness;

/// <summary>
/// The content of a directory tree at one moment: every file with its bytes and every sub-directory, by relative path with
/// <c>/</c> separators. Two snapshots are compared byte for byte.
/// </summary>
internal sealed class TreeSnapshot
{
	private readonly SortedDictionary<string, byte[]?> _entries;

	private TreeSnapshot(bool exists, SortedDictionary<string, byte[]?> entries)
	{
		Exists = exists;
		_entries = entries;
	}

	/// <summary>Gets a value indicating whether the directory existed when the snapshot was taken.</summary>
	internal bool Exists { get; }

	/// <summary>Gets the relative paths of all files and directories in ordinal order.</summary>
	internal IReadOnlyList<string> Paths => [.. _entries.Keys];

	/// <summary>Gets the relative paths of the files directly in the directory (no sub-directory content), in ordinal order.</summary>
	internal IReadOnlyList<string> TopLevelFiles => [.. _entries.Where(static pair => pair.Value is not null && !pair.Key.Contains('/', StringComparison.Ordinal)).Select(static pair => pair.Key)];

	/// <summary>Takes a snapshot of a directory (empty and not existing when the path is no directory).</summary>
	/// <param name="directory">The directory.</param>
	/// <returns>The snapshot.</returns>
	internal static TreeSnapshot Take(string directory)
	{
		ArgumentNullException.ThrowIfNull(directory);
		SortedDictionary<string, byte[]?> entries = new(StringComparer.Ordinal);
		bool exists = Directory.Exists(directory);
		if (exists)
		{
			foreach (string path in Directory.EnumerateFileSystemEntries(directory, "*", SearchOption.AllDirectories))
			{
				string relative = Path.GetRelativePath(directory, path).Replace('\\', '/');
				entries[relative] = Directory.Exists(path) ? null : File.ReadAllBytes(path);
			}
		}

		return new TreeSnapshot(exists, entries);
	}

	/// <summary>Returns the bytes of a file of the snapshot.</summary>
	/// <param name="relativePath">The relative path.</param>
	/// <returns>The bytes.</returns>
	internal byte[] BytesOf(string relativePath)
	{
		ArgumentNullException.ThrowIfNull(relativePath);
		if (!_entries.TryGetValue(relativePath, out byte[]? bytes) || bytes is null)
		{
			Assert.Fail($"The snapshot holds no file '{relativePath}'; it holds: {string.Join(", ", _entries.Keys)}");
		}

		return bytes;
	}

	/// <summary>Returns the text of a file of the snapshot, decoded as strict UTF-8.</summary>
	/// <param name="relativePath">The relative path.</param>
	/// <returns>The text.</returns>
	internal string TextOf(string relativePath)
	{
		return Texts.StrictUtf8(BytesOf(relativePath));
	}

	/// <summary>Fails unless the other snapshot holds the same entries with the same bytes.</summary>
	/// <param name="actual">The snapshot taken later.</param>
	/// <param name="description">What is compared, for the message.</param>
	internal void AssertSameAs(TreeSnapshot actual, string description)
	{
		ArgumentNullException.ThrowIfNull(actual);
		Assert.True(Exists == actual.Exists, $"{description}: the directory {(Exists ? "disappeared" : "was created")}.");
		Assert.Equal(_entries.Keys.ToArray(), actual._entries.Keys.ToArray());
		foreach (KeyValuePair<string, byte[]?> pair in _entries)
		{
			byte[]? other = actual._entries[pair.Key];
			if (pair.Value is null)
			{
				Assert.True(other is null, $"{description}: '{pair.Key}' was a directory and is a file now.");
				continue;
			}

			Assert.True(other is not null, $"{description}: '{pair.Key}' was a file and is a directory now.");
			Assert.True(pair.Value.AsSpan().SequenceEqual(other), $"{description}: the file '{pair.Key}' changed.");
		}
	}
}
