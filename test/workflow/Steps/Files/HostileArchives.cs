// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Formats.Tar;
using System.IO.Compression;
using System.Text;

namespace GoldBull.Workflow.Steps.Files;

/// <summary>Builds archives in memory, also such as no archiver would write.</summary>
internal static class HostileArchives
{
	private const int BLOCK = 512;

	/// <summary>A zip archive with one entry per name, whose attributes and content the caller sets.</summary>
	public static byte[] Zip(params (string Name, byte[] Content, int Attributes)[] entries)
	{
		using MemoryStream file = new();
		using (ZipArchive zip = new(file, ZipArchiveMode.Create, leaveOpen: true))
		{
			foreach ((string name, byte[] content, int attributes) in entries)
			{
				ZipArchiveEntry entry = zip.CreateEntry(name);
				entry.ExternalAttributes = attributes;
				using Stream stream = entry.Open();
				stream.Write(content);
			}
		}

		return file.ToArray();
	}

	public static byte[] Zip(params string[] names)
		=> Zip([.. names.Select(name => (name, name.EndsWith('/') ? Array.Empty<byte>() : "evil"u8.ToArray(), 0))]);

	/// <summary>The attributes of a zip entry that a Unix archiver gives a file of the given type.</summary>
	public static int UnixType(int type) => unchecked((type | 0x1A4) << 16);

	/// <summary>Changes what every header of a one entry zip states about that entry.</summary>
	public static byte[] PatchZip(byte[] zip, int? size = null, bool encrypted = false, uint? checksum = null)
	{
		byte[] patched = [.. zip];

		// The local header and the central directory record, with the offsets of their flags, their CRC-32 and the expanded size
		foreach ((uint signature, int flags, int crc, int length) in new[] { (0x04034B50U, 6, 14, 22), (0x02014B50U, 8, 16, 24) })
		{
			int at = Find(patched, signature);
			if (size is { } stated)
			{
				BinaryPrimitives.WriteInt32LittleEndian(patched.AsSpan(at + length), stated);
			}

			if (checksum is { } claimed)
			{
				BinaryPrimitives.WriteUInt32LittleEndian(patched.AsSpan(at + crc), claimed);
			}

			if (encrypted)
			{
				patched[at + flags] |= 1;
			}
		}

		return patched;
	}

	public static byte[] Tar(params TarEntry[] entries)
	{
		using MemoryStream file = new();
		using (TarWriter tar = new(file, TarEntryFormat.Pax, leaveOpen: true))
		{
			foreach (TarEntry entry in entries)
			{
				tar.WriteEntry(entry);
			}
		}

		return file.ToArray();
	}

	public static PaxTarEntry TarFile(string name, string text = "evil")
		=> new(TarEntryType.RegularFile, name) { DataStream = new MemoryStream(Encoding.UTF8.GetBytes(text)) };

	/// <summary>A lone tar header block with a valid checksum, stating any size.</summary>
	public static byte[] TarHeader(char type, long size)
	{
		byte[] field = new byte[12];
		Encoding.ASCII.GetBytes(Convert.ToString(size, 8).PadLeft(11, '0'), field);
		return TarHeader(type, field);
	}

	/// <summary>A lone tar header block with a valid checksum and a size field as given.</summary>
	public static byte[] TarHeader(char type, ReadOnlySpan<byte> sizeField)
	{
		byte[] header = new byte[BLOCK];
		"header"u8.CopyTo(header);
		"0000644\0"u8.CopyTo(header.AsSpan(100));
		sizeField.CopyTo(header.AsSpan(124, 12));
		header[156] = (byte)type;
		"ustar\000"u8.CopyTo(header.AsSpan(257));
		header.AsSpan(148, 8).Fill((byte)' ');
		int checksum = header.Sum(static value => value);
		Encoding.ASCII.GetBytes(Convert.ToString(checksum, 8).PadLeft(6, '0') + "\0 ", header.AsSpan(148));
		return header;
	}

	public static byte[] GZip(byte[] content)
	{
		using MemoryStream file = new();
		using (GZipStream gzip = new(file, CompressionMode.Compress, leaveOpen: true))
		{
			gzip.Write(content);
		}

		return file.ToArray();
	}

	private static int Find(byte[] bytes, uint signature)
	{
		for (int at = 0; at <= bytes.Length - sizeof(uint); at++)
		{
			if (BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(at)) == signature)
			{
				return at;
			}
		}

		throw new InvalidOperationException("The signature is not in the archive.");
	}
}
