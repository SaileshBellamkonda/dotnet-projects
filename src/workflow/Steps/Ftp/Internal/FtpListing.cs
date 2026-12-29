// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace GoldBull.Workflow.Steps.Ftp.Internal;

/// <summary>Reads the listings of a server, one line at a time and within limits.</summary>
/// <remarks>
/// FluentFTP collects a whole listing before it returns any of it, and its parsers trim names. A name that is off by a space names another
/// file, so the lines are read here and a name is taken exactly as it stands.
/// </remarks>
internal static partial class FtpListing
{
	// A name of 1024 characters and the facts or columns before it stay well below this
	private const int MAX_LINE_BYTES = 8_192;

	// Some hundred thousand entries; it ends a listing that never does, whatever its lines hold
	private const long MAX_LISTING_BYTES = 64 * 1024 * 1024;

	private const string UNREADABLE =
		"The server lists a folder in a form that cannot be read. Without MLSD, the Ftp steps read the Unix form of 'ls -l' only.";

	/// <summary>Reads the lines of a listing as they arrive.</summary>
	/// <param name="data">The data connection.</param>
	/// <param name="encoding">The encoding of the names.</param>
	/// <param name="cancellationToken">The token of the step.</param>
	/// <returns>The lines, without their line breaks.</returns>
	/// <exception cref="FtpReplyLimitException">A line or the whole listing is longer than what is read.</exception>
	/// <exception cref="IOException">The listing ends inside a line, which may have cut a name short.</exception>
	public static async IAsyncEnumerable<string> ReadLinesAsync(
		Stream data, Encoding encoding, [EnumeratorCancellation] CancellationToken cancellationToken)
	{
		byte[] buffer = new byte[MAX_LINE_BYTES];
		int held = 0;
		long total = 0;
		int read;
		while ((read = await data.ReadAsync(buffer.AsMemory(held), cancellationToken).ConfigureAwait(false)) > 0)
		{
			total += read;
			if (total > MAX_LISTING_BYTES)
			{
				throw new FtpReplyLimitException();
			}

			held += read;
			int start = 0;
			int end;
			while ((end = Array.IndexOf(buffer, (byte)'\n', start, held - start)) >= 0)
			{
				int length = end - start;
				yield return encoding.GetString(buffer, start, length > 0 && buffer[end - 1] == '\r' ? length - 1 : length);
				start = end + 1;
			}

			held -= start;
			if (held == buffer.Length)
			{
				throw new FtpReplyLimitException();
			}

			buffer.AsSpan(start, held).CopyTo(buffer);
		}

		if (held > 0)
		{
			throw new IOException("The listing of the server ended inside a line.");
		}
	}

	/// <summary>Reads a line of MLSD, or the line of MLST that holds the facts (RFC 3659).</summary>
	/// <param name="line">The facts, a space and the name.</param>
	/// <returns>The entry; the folder itself has the name <c>.</c> and the one above it <c>..</c>.</returns>
	/// <exception cref="InvalidOperationException">The line has no such form.</exception>
	public static FtpRemoteEntry ParseFacts(string line)
	{
		// Every fact ends in ';', so the first "; " is where the name begins
		int space = line.StartsWith(' ') ? 0 : line.IndexOf("; ", StringComparison.Ordinal) + 1;
		if (space == 0 && !line.StartsWith(' '))
		{
			throw new InvalidOperationException(UNREADABLE);
		}

		string name = line[(space + 1)..];
		string type = string.Empty;
		long size = 0;
		DateTime? modified = null;
		foreach (string fact in line[..space].Split(';', StringSplitOptions.RemoveEmptyEntries))
		{
			int equals = fact.IndexOf('=', StringComparison.Ordinal);
			string value = fact[(equals + 1)..];
			switch (fact[..Math.Max(0, equals)].ToUpperInvariant())
			{
				case "TYPE":
					type = value.ToUpperInvariant();
					break;
				case "SIZE":
					_ = long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out size);
					break;
				case "MODIFY":
					modified = ParseTime(value);
					break;
			}
		}

		return new FtpRemoteEntry(
			type switch { "CDIR" => ".", "PDIR" => "..", _ => name },
			type is "DIR" or "CDIR" or "PDIR",
			type.Contains("LINK", StringComparison.Ordinal),
			size,
			modified);
	}

	/// <summary>Reads a line of <c>LIST</c> in the form of <c>ls -l</c>.</summary>
	/// <param name="line">The line.</param>
	/// <returns>The entry, or <see langword="null"/> for a line that names none.</returns>
	/// <exception cref="InvalidOperationException">The line has another form, or does not say where the name of a link ends.</exception>
	/// <remarks>
	/// No time is taken from it: the line gives the local time of the server without its zone, and for a recent file without its year.
	/// </remarks>
	public static FtpRemoteEntry? ParseUnix(string line)
	{
		if (line.Length == 0 || line.StartsWith("total ", StringComparison.Ordinal))
		{
			return null;
		}

		Match match = UnixLine().Match(line);
		if (!match.Success || !long.TryParse(match.Groups["size"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out long size))
		{
			throw new InvalidOperationException(UNREADABLE);
		}

		char type = match.Groups["type"].Value[0];
		string name = match.Groups["name"].Value;
		if (type == 'l')
		{
			// A name that holds the arrow itself cannot be told from where the link leads
			int arrow = name.IndexOf(" -> ", StringComparison.Ordinal);
			name = arrow > 0 && name.LastIndexOf(" -> ", StringComparison.Ordinal) == arrow
				? name[..arrow]
				: throw new InvalidOperationException(UNREADABLE);
		}

		return new FtpRemoteEntry(name, type == 'd', type == 'l', size, ModifiedUtc: null);
	}

	// The first 14 digits are the time in UTC; a fraction may follow
	private static DateTime? ParseTime(string value)
		=> value.Length >= 14 && DateTime.TryParseExact(
			value.AsSpan(0, 14), "yyyyMMddHHmmss", CultureInfo.InvariantCulture,
			DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTime time)
			? time
			: null;

	// Type and rights, any columns, then size, month, day, time or year, one space and the name as it is
	[GeneratedRegex(
		@"^(?<type>[-dlbcps])\S*\s+(?:.*?\s)??(?<size>\d+)\s+(?:Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec)\s+\d{1,2}\s+(?:\d{1,2}:\d{2}|\d{4}) (?<name>.*)$",
		RegexOptions.CultureInvariant,
		matchTimeoutMilliseconds: 1000)]
	private static partial Regex UnixLine();
}
