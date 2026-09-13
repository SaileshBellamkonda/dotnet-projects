// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <content>The readers of the replies: pure functions from the text between the echo of a command and the prompt to the answer.</content>
internal sealed partial class CiscoIosFileTransferCommandSet
{
	/// <summary>The length of an MD5 digest in hexadecimal digits.</summary>
	private const int DIGEST_LENGTH = 32;

	/// <summary>The longest time in milliseconds that a regular expression may run on a reply.</summary>
	private const int REGEX_TIMEOUT_MILLISECONDS = 500;

	/// <summary>The words that start the banner line of a listing, in the letter case the device prints them in.</summary>
	private const string BANNER_PREFIX = "Directory of ";

	/// <summary>The start of the report of a command line that the device could not parse.</summary>
	private const string INVALID_INPUT_MARKER = "% Invalid";

	/// <summary>The start of the report of a command that the device could parse but not carry out.</summary>
	private const string COMMAND_ERROR_MARKER = "%Error:";

	/// <summary>The number of columns of the shortest row of a listing: index, permissions, size, date, time, and name.</summary>
	private const int MINIMUM_ROW_COLUMNS = 6;

	/// <summary>The position of the permissions in a row.</summary>
	private const int PERMISSIONS_COLUMN = 1;

	/// <summary>The position of the size in a row.</summary>
	private const int SIZE_COLUMN = 2;

	/// <summary>The length of the permissions of a row, such as <c>-rw-</c> or <c>drwx</c>.</summary>
	private const int PERMISSIONS_LENGTH = 4;

	/// <summary>The characters that the permissions of a row are made of. They tell a row apart from the footer, which also starts with a number.</summary>
	private static readonly SearchValues<char> _permissionCharacters = SearchValues.Create("-dlrwx");

	/// <summary>The characters that are allowed in a device name after its first letter.</summary>
	private static readonly SearchValues<char> _deviceNameCharacters = SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_-");

	/// <summary>The characters that are allowed in a segment of the directory path of a file system.</summary>
	private static readonly SearchValues<char> _segmentCharacters = SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789._-");

	/// <summary>Tells whether a reply holds the report of a command that the device rejected.</summary>
	/// <param name="reply">The reply.</param>
	/// <returns><see langword="true"/> when the reply holds <c>% Invalid</c> or <c>%Error:</c> anywhere, in that letter case.</returns>
	private static bool IsRejected(string reply) =>
		reply.Contains(INVALID_INPUT_MARKER, StringComparison.Ordinal) || reply.Contains(COMMAND_ERROR_MARKER, StringComparison.Ordinal);

	/// <summary>Reads the name of the file system from the listing that <c>dir</c> prints.</summary>
	/// <param name="listing">The reply to <c>dir</c>.</param>
	/// <returns>The text between the words of the first banner line and its last slash, which passes <see cref="IsFileSystemName"/>.</returns>
	/// <exception cref="DeviceFileTransferException">Thrown when there is no banner line, when it holds no slash, or when the text is not a file system name.</exception>
	private static string ReadFileSystem(string listing)
	{
		foreach (string line in listing.Split('\n'))
		{
			if (!line.StartsWith(BANNER_PREFIX, StringComparison.Ordinal))
			{
				continue;
			}

			string path = line[BANNER_PREFIX.Length..].TrimEnd();
			int slash = path.LastIndexOf('/');
			if (slash < 0 || !IsFileSystemName(path[..slash]))
			{
				break;
			}

			return path[..slash];
		}

		throw Fail("The device did not report a usable file system.");
	}

	/// <summary>Gets the name of the file that a path names.</summary>
	/// <param name="fullPath">The full remote path.</param>
	/// <returns>The last segment of the path.</returns>
	/// <exception cref="DeviceFileTransferException">Thrown when the path ends in a colon or a slash, or in a segment that names a directory (<c>.</c> or <c>..</c>).</exception>
	private static string RequireFileName(string fullPath)
	{
		string name = BaseName(fullPath);
		return name is "" or "." or ".." ? throw Fail("The remote path does not name a file.") : name;
	}

	/// <summary>Tells whether a reply to the <c>dir</c> of a file says that the file is missing.</summary>
	/// <param name="reply">The reply.</param>
	/// <param name="fullPath">The path the command named.</param>
	/// <returns>
	/// <see langword="true"/> only when the one line of the reply that is not blank is <c>%Error opening &lt;path&gt; (No such file or directory)</c>, where the path names the file of <paramref name="fullPath"/>
	/// (<see cref="NamesSameFile"/>). Any other text, the same report for another file included, is not an answer: the reply decides whether an upload may write without <see cref="FileTransferRequest.Overwrite"/>.
	/// </returns>
	private static bool IsMissingFileReply(string reply, string fullPath)
	{
		const string PREFIX = "%Error opening ";
		const string SUFFIX = " (No such file or directory)";

		ReadOnlySpan<char> line = reply.AsSpan().Trim();
		return line.StartsWith(PREFIX, StringComparison.Ordinal)
			&& line.EndsWith(SUFFIX, StringComparison.Ordinal)
			&& line.Length > PREFIX.Length + SUFFIX.Length
			&& NamesSameFile(line[PREFIX.Length..^SUFFIX.Length], fullPath);
	}

	/// <summary>Tells whether a path that the device printed names the file of the path that was typed.</summary>
	/// <param name="reported">The path in the reply.</param>
	/// <param name="fullPath">The path the command named.</param>
	/// <returns>
	/// <see langword="true"/> when both are the same text, or when both start with the name of a file system and hold the same path behind it. The name may differ, because IOS XE answers for <c>flash:</c> with <c>bootflash:</c>,
	/// and one slash after the colon counts for nothing.
	/// </returns>
	private static bool NamesSameFile(ReadOnlySpan<char> reported, string fullPath)
	{
		if (reported.SequenceEqual(fullPath))
		{
			return true;
		}

		return TryGetPathInFileSystem(reported, out ReadOnlySpan<char> printed) && TryGetPathInFileSystem(fullPath, out ReadOnlySpan<char> typed) && printed.SequenceEqual(typed);
	}

	private static bool TryGetPathInFileSystem(ReadOnlySpan<char> path, out ReadOnlySpan<char> rest)
	{
		int colon = path.IndexOf(':');
		if (colon < 1 || !IsDeviceName(path[..colon]))
		{
			rest = default;
			return false;
		}

		rest = path[(colon + 1)..];
		if (rest.StartsWith('/'))
		{
			rest = rest[1..];
		}

		return true;
	}

	/// <summary>Finds the row of a file in a listing.</summary>
	/// <param name="listing">The reply to the <c>dir</c> of the file.</param>
	/// <param name="name">The name of the file, compared as text.</param>
	/// <returns>
	/// The columns of the first row below the banner line whose last column is <paramref name="name"/>, or <see langword="null"/> when there is none. A row starts with an index in digits and the permissions, and holds at
	/// least <see cref="MINIMUM_ROW_COLUMNS"/> columns; the date may take more than one of them, so the name is read from the end. A name in a remote path holds no white space, so it is always one column.
	/// </returns>
	private static string[]? FindRow(string listing, string name)
	{
		bool belowBanner = false;
		foreach (string line in listing.Split('\n'))
		{
			if (line.StartsWith(BANNER_PREFIX, StringComparison.Ordinal))
			{
				belowBanner = true;
				continue;
			}

			string[] columns = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
			if (belowBanner
				&& columns.Length >= MINIMUM_ROW_COLUMNS
				&& !columns[0].AsSpan().ContainsAnyExceptInRange('0', '9')
				&& columns[PERMISSIONS_COLUMN].Length == PERMISSIONS_LENGTH
				&& !columns[PERMISSIONS_COLUMN].AsSpan().ContainsAnyExcept(_permissionCharacters)
				&& string.Equals(columns[^1], name, StringComparison.Ordinal))
			{
				return columns;
			}
		}

		return null;
	}

	/// <summary>Reads the free space from the summary line of a listing.</summary>
	/// <param name="listing">The reply to a <c>dir</c> of a file system.</param>
	/// <returns>The free space in bytes.</returns>
	/// <remarks>The summary line is <c>&lt;total&gt; bytes total (&lt;free&gt; bytes free)</c>. A listing without that form holds no figure that can be trusted, so no other wording is converted.</remarks>
	/// <exception cref="DeviceFileTransferException">Thrown when the listing holds no such line, or when the figure does not fit a 64-bit integer.</exception>
	private static long ReadFreeSpace(string listing)
	{
		Match match = SummaryLine().Match(listing);
		return match.Success && long.TryParse(match.Groups["free"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out long free)
			? free
			: throw Fail("The free space of the device file system could not be read.");
	}

	/// <summary>Reads the digest of a file from the reply to <c>verify /md5</c>.</summary>
	/// <param name="reply">The reply, with its progress characters.</param>
	/// <param name="fullPath">The path the command named.</param>
	/// <returns>The 32 hexadecimal digits, as printed.</returns>
	/// <remarks>
	/// The digest follows <c>verify /md5 (&lt;path&gt;) = </c> on a line of its own, where the path names the file of <paramref name="fullPath"/> (<see cref="NamesSameFile"/>). The progress characters (dots, <c>Done!</c>) come before it and may share its line, so the form is searched for in the line and not at its
	/// start. The first line that holds the form with exactly 32 hexadecimal digits behind it gives the digest.
	/// </remarks>
	/// <exception cref="DeviceFileTransferException">Thrown when no line holds the form with a digest behind it.</exception>
	private static string ReadDigest(string reply, string fullPath)
	{
		const string COMMAND = "verify /md5 (";
		const string EQUALS_SIGN = ") = ";
		foreach (string line in reply.Split('\n'))
		{
			int at = line.IndexOf(COMMAND, StringComparison.Ordinal);
			if (at < 0)
			{
				continue;
			}

			ReadOnlySpan<char> report = line.AsSpan(at + COMMAND.Length).TrimEnd();
			int end = report.LastIndexOf(EQUALS_SIGN, StringComparison.Ordinal);
			if (end < 0 || !NamesSameFile(report[..end], fullPath))
			{
				continue;
			}

			ReadOnlySpan<char> value = report[(end + EQUALS_SIGN.Length)..];
			if (value.Length == DIGEST_LENGTH && IsHexadecimal(value))
			{
				return value.ToString();
			}
		}

		throw Fail("The device did not return an MD5 digest for the file.");
	}

	/// <summary>Tells whether a name is a file system: a device name and a colon, optionally followed by a directory path.</summary>
	/// <param name="value">The name.</param>
	/// <returns><see langword="true"/> for <c>flash:</c>, <c>flash:/</c>, and <c>flash:/a/b/</c>; <see langword="false"/> for a second colon, a doubled slash, a character outside the allowed sets, and anything after the name that does not start with a slash.</returns>
	private static bool IsFileSystemName(string value)
	{
		int colon = value.IndexOf(':', StringComparison.Ordinal);
		if (colon < 1 || !IsDeviceName(value.AsSpan(0, colon)))
		{
			return false;
		}

		ReadOnlySpan<char> rest = value.AsSpan(colon + 1);
		if (rest.IsEmpty)
		{
			return true;
		}

		if (rest[0] != '/')
		{
			return false;
		}

		// A trailing slash ends the last segment; an empty segment anywhere else is a doubled slash.
		ReadOnlySpan<char> segments = rest[1..];
		while (!segments.IsEmpty)
		{
			int slash = segments.IndexOf('/');
			ReadOnlySpan<char> segment = slash < 0 ? segments : segments[..slash];
			if (segment.IsEmpty || segment.ContainsAnyExcept(_segmentCharacters))
			{
				return false;
			}

			segments = slash < 0 ? default : segments[(slash + 1)..];
		}

		return true;
	}

	/// <summary>Tells whether a text is a device name: a letter, then letters, digits, underscores, and hyphens.</summary>
	/// <param name="value">The text, without the colon.</param>
	/// <returns><see langword="true"/> when the text is a device name.</returns>
	private static bool IsDeviceName(ReadOnlySpan<char> value) =>
		!value.IsEmpty && char.IsAsciiLetter(value[0]) && !value[1..].ContainsAnyExcept(_deviceNameCharacters);

	/// <summary>Tells whether every character of a text is a hexadecimal digit of either case.</summary>
	/// <param name="value">The text.</param>
	/// <returns><see langword="true"/> when the text holds only hexadecimal digits.</returns>
	private static bool IsHexadecimal(ReadOnlySpan<char> value)
	{
		foreach (char c in value)
		{
			if (!char.IsAsciiHexDigit(c))
			{
				return false;
			}
		}

		return true;
	}

	[GeneratedRegex(@"^[0-9]+ bytes total \((?<free>[0-9]+) bytes free\)", RegexOptions.Multiline | RegexOptions.CultureInvariant, REGEX_TIMEOUT_MILLISECONDS)]
	private static partial Regex SummaryLine();
}
