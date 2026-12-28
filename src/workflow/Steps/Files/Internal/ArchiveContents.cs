// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Files.Internal;

/// <summary>One file or folder that goes into an archive.</summary>
/// <param name="Name">The name in the archive, with <c>/</c> between its parts and none at its end.</param>
/// <param name="Path">Where it is.</param>
/// <param name="IsFolder">Whether it is a folder.</param>
/// <param name="ModifiedAt">When it was last written, in UTC.</param>
/// <param name="Mode">Its Unix permissions, or <see langword="null"/> on Windows.</param>
internal sealed record ArchiveItem(string Name, string Path, bool IsFolder, DateTime ModifiedAt, UnixFileMode? Mode);

/// <summary>What goes into an archive. The limits apply as each item is added, before any content is read.</summary>
internal sealed class ArchiveContents(int maxEntries, long maxBytes)
{
	private readonly List<ArchiveItem> _items = [];
	private long _byteCount;

	public IReadOnlyList<ArchiveItem> Items => _items;

	public int FileCount { get; private set; }

	/// <summary>Gets the permissions that every item allows, or <see langword="null"/> on Windows.</summary>
	public UnixFileMode? CommonMode { get; private set; }

	public void Add(string name, FileSystemInfo entry)
	{
		// Windows reads these as a separator or a drive, so the archive could unpack outside its folder there
		if (name.AsSpan().ContainsAny('\\', ':'))
		{
			throw Refusal.Because($"'{entry.FullName}' has a backslash or a colon in its name, which an archive cannot hold safely.");
		}

		if (_items.Count == maxEntries)
		{
			throw Refusal.Because($"The archive would hold more than {maxEntries} entries.");
		}

		if (entry is FileInfo file)
		{
			long length = file.Length;
			if (length > maxBytes - _byteCount)
			{
				throw Refusal.TooLarge(maxBytes);
			}

			_byteCount += length;
			FileCount++;
		}

		UnixFileMode? mode = FileContent.ModeOf(entry.FullName);
		CommonMode = _items.Count == 0 ? mode : CommonMode & mode;
		_items.Add(new ArchiveItem(name, entry.FullName, entry is DirectoryInfo, entry.LastWriteTimeUtc, mode));
	}
}
