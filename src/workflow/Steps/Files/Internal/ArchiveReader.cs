// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Formats.Tar;
using System.IO.Compression;

namespace GoldBull.Workflow.Steps.Files.Internal;

/// <summary>Reads a hostile zip or tar archive into an <see cref="ExtractedTree"/>. Only files and folders are taken.</summary>
internal static class ArchiveReader
{
	// The Unix file type that a zip entry may carry above its permissions
	private const int ZIP_FILE_TYPE = 0xF000;
	private const int ZIP_REGULAR_FILE = 0x8000;
	private const int ZIP_FOLDER = 0x4000;

	// Room for the index of a zip archive: what ends it, and each entry with a long name and extra fields
	private const long ZIP_INDEX_BYTES = 262_144;
	private const long ZIP_INDEX_ENTRY_BYTES = 1_024;

	// Room for the headers of a tar archive: what ends it, and each entry with its extended attributes
	private const long TAR_HEADER_BYTES = 1_048_576;
	private const long TAR_ENTRY_HEADER_BYTES = 4_096;

	/// <summary>Reads a zip archive.</summary>
	/// <param name="source">The seekable archive, which stays open.</param>
	/// <param name="tree">Where the entries go.</param>
	/// <param name="maxEntries">The most entries.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when every entry is written.</returns>
	public static async Task ZipAsync(Stream source, ExtractedTree tree, int maxEntries, CancellationToken cancellationToken)
	{
		// The whole index is held in memory, so what may be read for it is bounded before it is read
		ZipIndexStream index = new(source, ZIP_INDEX_BYTES + (maxEntries * ZIP_INDEX_ENTRY_BYTES));
		ZipArchive zip = await ZipArchive.CreateAsync(index, ZipArchiveMode.Read, leaveOpen: true, entryNameEncoding: null, cancellationToken)
			.ConfigureAwait(false);
		await using (zip.ConfigureAwait(false))
		{
			ReadOnlyCollection<ZipArchiveEntry> entries = zip.Entries;
			index.Release();
			if (entries.Count > maxEntries)
			{
				throw Refusal.Because($"The archive holds more than {maxEntries} entries.");
			}

			foreach (ZipArchiveEntry entry in entries)
			{
				cancellationToken.ThrowIfCancellationRequested();
				int type = (entry.ExternalAttributes >> 16) & ZIP_FILE_TYPE;
				if (type is not (0 or ZIP_REGULAR_FILE or ZIP_FOLDER))
				{
					throw SpecialEntry();
				}

				if (entry.IsEncrypted)
				{
					throw Refusal.Because("The archive holds an encrypted entry.");
				}

				if (type == ZIP_FOLDER || entry.FullName.EndsWith('/'))
				{
					RequireNoContent(entry.Length);
					tree.AddFolder(entry.FullName);
					continue;
				}

				await AddZipFileAsync(entry, tree, cancellationToken).ConfigureAwait(false);
			}
		}
	}

	// The runtime does not compare the content of an entry with its CRC-32, so a damaged one of the right size would pass
	private static async Task AddZipFileAsync(ZipArchiveEntry entry, ExtractedTree tree, CancellationToken cancellationToken)
	{
		Stream content = await entry.OpenAsync(cancellationToken).ConfigureAwait(false);
		await using (content.ConfigureAwait(false))
		{
			using Crc32Stream summed = new(content);
			await tree.AddFileAsync(entry.FullName, summed, entry.Length, cancellationToken).ConfigureAwait(false);
			if (summed.Checksum != entry.Crc32)
			{
				throw Refusal.Because("The content of an entry does not match its checksum.");
			}
		}
	}

	/// <summary>Reads a tar archive, which has to be complete up to what ends it.</summary>
	/// <param name="source">The archive, without compression. It stays open.</param>
	/// <param name="tree">Where the entries go.</param>
	/// <param name="maxEntries">The most entries.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when every entry is written.</returns>
	public static async Task TarAsync(Stream source, ExtractedTree tree, int maxEntries, CancellationToken cancellationToken)
	{
		TarHeaderGuard guarded = new(source, TAR_HEADER_BYTES + (maxEntries * TAR_ENTRY_HEADER_BYTES));
		TarReader tar = new(guarded, leaveOpen: true);
		await using (tar.ConfigureAwait(false))
		{
			while (await tar.GetNextEntryAsync(copyData: false, cancellationToken).ConfigureAwait(false) is { } entry)
			{
				switch (entry.EntryType)
				{
					// The comment that git puts first, for one
					case TarEntryType.GlobalExtendedAttributes:
						break;
					case TarEntryType.Directory:
						RequireNoContent(entry.Length);
						tree.AddFolder(entry.Name);
						break;
					case TarEntryType.RegularFile or TarEntryType.V7RegularFile when entry.Name.EndsWith('/'):
						RequireNoContent(entry.Length);
						tree.AddFolder(entry.Name);
						break;
					case TarEntryType.RegularFile or TarEntryType.V7RegularFile:
						guarded.ReadingContent = true;
						await tree.AddFileAsync(entry.Name, entry.DataStream ?? Stream.Null, entry.Length, cancellationToken).ConfigureAwait(false);
						guarded.ReadingContent = false;
						break;
					default:
						throw SpecialEntry();
				}
			}
		}

		// Without this a cut off archive would pass for one with fewer entries
		if (!guarded.EndsWithZeroBlock)
		{
			throw Refusal.Because("The tar archive is cut off: its end is missing.");
		}
	}

	private static StepFailureException SpecialEntry()
		=> Refusal.Because("The archive holds a link, a device or another entry that is not a file or a folder.");

	// Content that is not read would be taken for headers by what comes after it
	private static void RequireNoContent(long length)
	{
		if (length != 0)
		{
			throw Refusal.Because("A folder entry of the archive holds content.");
		}
	}
}
