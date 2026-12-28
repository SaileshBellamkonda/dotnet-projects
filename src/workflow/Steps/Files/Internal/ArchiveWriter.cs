// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Formats.Tar;
using System.IO.Compression;

namespace GoldBull.Workflow.Steps.Files.Internal;

/// <summary>Writes the items of an archive in one of the formats.</summary>
internal static class ArchiveWriter
{
	// The Unix file types that a zip entry carries above its permissions
	private const int ZIP_REGULAR_FILE = 0x8000;
	private const int ZIP_FOLDER = 0x4000;

	private const UnixFileMode DEFAULT_FOLDER_MODE =
		UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
		| UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;

	// A gzip member without content: GZipStream writes nothing at all for none, which a reader refuses
	private static readonly byte[] _emptyGZip = [0x1F, 0x8B, 0x08, 0, 0, 0, 0, 0, 0, 0xFF, 0x03, 0, 0, 0, 0, 0, 0, 0, 0, 0];

	/// <summary>Writes an archive of at most <paramref name="limit"/> bytes to <paramref name="target"/>, which stays open.</summary>
	/// <param name="target">Where the archive goes.</param>
	/// <param name="format">The format; for <see cref="FileArchiveFormat.GZip"/> the items are one file.</param>
	/// <param name="items">What to pack.</param>
	/// <param name="open">Opens the content of a file.</param>
	/// <param name="limit">The largest archive in bytes.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the archive is written.</returns>
	public static async Task WriteAsync(
		Stream target,
		FileArchiveFormat format,
		IReadOnlyList<ArchiveItem> items,
		Func<string, FixedLengthStream> open,
		long limit,
		CancellationToken cancellationToken)
	{
		CappedStream capped = new(target, limit, leaveOpen: true);
		await using (capped.ConfigureAwait(false))
		{
			switch (format)
			{
				case FileArchiveFormat.Zip:
					await ZipAsync(capped, items, open, cancellationToken).ConfigureAwait(false);
					break;
				case FileArchiveFormat.Tar:
					await TarAsync(capped, items, open, cancellationToken).ConfigureAwait(false);
					break;
				case FileArchiveFormat.TarGz:
					GZipStream compressed = new(capped, CompressionLevel.Optimal, leaveOpen: true);
					await using (compressed.ConfigureAwait(false))
					{
						await TarAsync(compressed, items, open, cancellationToken).ConfigureAwait(false);
					}

					break;
				default:
					await GZipAsync(capped, items[0], open, cancellationToken).ConfigureAwait(false);
					break;
			}
		}
	}

	private static async Task ZipAsync(Stream target, IReadOnlyList<ArchiveItem> items, Func<string, FixedLengthStream> open, CancellationToken cancellationToken)
	{
		ZipArchive zip = await ZipArchive.CreateAsync(target, ZipArchiveMode.Create, leaveOpen: true, entryNameEncoding: null, cancellationToken)
			.ConfigureAwait(false);
		await using (zip.ConfigureAwait(false))
		{
			foreach (ArchiveItem item in items)
			{
				cancellationToken.ThrowIfCancellationRequested();
				ZipArchiveEntry entry = zip.CreateEntry(item.IsFolder ? $"{item.Name}/" : item.Name, CompressionLevel.Optimal);
				entry.LastWriteTime = ZipTime(item.ModifiedAt);
				if (item.Mode is { } mode)
				{
					entry.ExternalAttributes = ((item.IsFolder ? ZIP_FOLDER : ZIP_REGULAR_FILE) | (int)mode) << 16;
				}

				if (item.IsFolder)
				{
					continue;
				}

				FixedLengthStream content = open(item.Path);
				await using (content.ConfigureAwait(false))
				{
					Stream packed = await entry.OpenAsync(cancellationToken).ConfigureAwait(false);
					await using (packed.ConfigureAwait(false))
					{
						await content.CopyToAsync(packed, cancellationToken).ConfigureAwait(false);
					}
				}
			}
		}
	}

	private static async Task TarAsync(Stream target, IReadOnlyList<ArchiveItem> items, Func<string, FixedLengthStream> open, CancellationToken cancellationToken)
	{
		TarWriter tar = new(target, TarEntryFormat.Pax, leaveOpen: true);
		await using (tar.ConfigureAwait(false))
		{
			foreach (ArchiveItem item in items)
			{
				cancellationToken.ThrowIfCancellationRequested();
				PaxTarEntry entry = item.IsFolder
					? new PaxTarEntry(TarEntryType.Directory, $"{item.Name}/") { Mode = item.Mode ?? DEFAULT_FOLDER_MODE }
					: new PaxTarEntry(TarEntryType.RegularFile, item.Name);
				entry.ModificationTime = item.ModifiedAt;
				if (item.IsFolder)
				{
					await tar.WriteEntryAsync(entry, cancellationToken).ConfigureAwait(false);
					continue;
				}

				if (item.Mode is { } mode)
				{
					entry.Mode = mode;
				}

				FixedLengthStream content = open(item.Path);
				await using (content.ConfigureAwait(false))
				{
					entry.DataStream = content;
					await tar.WriteEntryAsync(entry, cancellationToken).ConfigureAwait(false);
				}
			}
		}
	}

	private static async Task GZipAsync(Stream target, ArchiveItem item, Func<string, FixedLengthStream> open, CancellationToken cancellationToken)
	{
		FixedLengthStream content = open(item.Path);
		await using (content.ConfigureAwait(false))
		{
			if (content.Length == 0)
			{
				await target.WriteAsync(_emptyGZip, cancellationToken).ConfigureAwait(false);
				return;
			}

			GZipStream compressed = new(target, CompressionLevel.Optimal, leaveOpen: true);
			await using (compressed.ConfigureAwait(false))
			{
				await content.CopyToAsync(compressed, cancellationToken).ConfigureAwait(false);
			}
		}
	}

	// A zip time has no years outside this range
	private static DateTimeOffset ZipTime(DateTime modifiedAt)
	{
		DateTime local = modifiedAt.ToLocalTime();
		int year = Math.Clamp(local.Year, 1980, 2107);
		return new DateTimeOffset(year == local.Year ? local : new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Local));
	}
}
