// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.Connections;

/// <summary>Builds the URI of a request to the service of a connection, which a step library does in no other way.</summary>
/// <remarks>
/// <para>
/// <c>HttpClient</c> joins a relative URI to its base address before any handler runs. The join removes dot segments, turns <c>//host</c> into another origin and
/// drops the last segment of a base address without a trailing slash, so a path that comes from workflow input is checked here, as it was written.
/// </para>
/// <para>
/// A path is refused when it starts with a scheme and <c>//</c> or with <c>//</c>, when it holds a backslash, a fragment, a control or direction mark character or
/// half a surrogate pair, when it ends with a space, or when a segment before the query is <c>.</c> or <c>..</c>. A segment is read as written and percent decoded
/// up to three times, between <c>/</c>, <c>%2F</c> and <c>%5C</c>, and up to a <c>;</c>; a path that can still be decoded after that is refused too. A query is
/// passed on as given.
/// </para>
/// <para>
/// One leading <c>/</c> is taken off and the rest is joined below the path of the base address, whether that ends with a slash or not. As with any relative
/// reference, the query of the base address is not kept. An empty path gives the base address as it is, and a path that is only a query is added to it.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public static class ConnectionRequestUri
{
	// How often a path is percent decoded in the search for a dot segment. A proxy in front of a service may decode once more than the service does.
	private const int MAX_DECODINGS = 3;

	private static readonly SearchValues<char> _segmentEnds = SearchValues.Create(";?#");

	/// <summary>Joins a relative path below the base address of a connection.</summary>
	/// <param name="connectionName">The name of the connection, which the exception names.</param>
	/// <param name="baseAddress">The configured address of the service.</param>
	/// <param name="relativePath">The path below the address, with its query when it has one.</param>
	/// <returns>The URI of the request.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="baseAddress"/> is not absolute.</exception>
	/// <exception cref="ConnectionException">
	/// Thrown with <see cref="ConnectionFailureReason.RequestRefused"/> when the path is refused. The message holds neither the address nor the path.
	/// </exception>
	public static Uri Create(string connectionName, Uri baseAddress, string relativePath)
	{
		ArgumentNullException.ThrowIfNull(connectionName);
		ArgumentNullException.ThrowIfNull(baseAddress);
		ArgumentNullException.ThrowIfNull(relativePath);
		if (!baseAddress.IsAbsoluteUri)
		{
			throw new ArgumentException("The base address must be absolute.", nameof(baseAddress));
		}

		if (!IsAccepted(relativePath))
		{
			throw Refused(connectionName);
		}

		string path = relativePath is ['/', .. string rest] ? rest : relativePath;
		if (path.Length == 0)
		{
			return baseAddress;
		}

		try
		{
			if (path[0] == '?')
			{
				string query = baseAddress.Query;
				return new Uri(baseAddress, query.Length > 1 ? $"{query}&{path[1..]}" : path);
			}

			string address = baseAddress.GetLeftPart(UriPartial.Path);
			Uri directory = new(address.EndsWith('/') ? address : address + "/");

			// "./" keeps a first segment with a colon a path.
			Uri result = new(directory, "./" + path);
			return directory.IsBaseOf(result) ? result : throw Refused(connectionName);
		}
		catch (UriFormatException)
		{
			// The message of the parser can quote what it was given.
			throw Refused(connectionName);
		}
	}

	private static ConnectionException Refused(string connectionName) => new(connectionName, ConnectionFailureReason.RequestRefused);

	private static bool IsAccepted(string relativePath)
	{
		if (relativePath.StartsWith("//", StringComparison.Ordinal) || relativePath.EndsWith(' ') || !HoldsOnlyKeptCharacters(relativePath))
		{
			return false;
		}

		int query = relativePath.IndexOf('?', StringComparison.Ordinal);
		string path = query < 0 ? relativePath : relativePath[..query];

		return !StartsWithAScheme(path) && !HoldsADotSegment(path);
	}

	// The URI class drops the direction marks and control characters and replaces half a surrogate pair; a backslash it reads as a slash, and # starts a fragment.
	private static bool HoldsOnlyKeptCharacters(string value)
	{
		for (int index = 0; index < value.Length; index++)
		{
			char character = value[index];
			if (character is '\\' or '#' or '\u200E' or '\u200F' or (>= '\u202A' and <= '\u202E') || char.IsControl(character))
			{
				return false;
			}

			if (char.IsSurrogate(character))
			{
				if (!char.IsHighSurrogate(character) || index + 1 == value.Length || !char.IsLowSurrogate(value[index + 1]))
				{
					return false;
				}

				index++;
			}
		}

		return true;
	}

	private static bool StartsWithAScheme(string path)
	{
		string unprefixed = path is ['/', .. string rest] ? rest : path;
		int separator = unprefixed.IndexOf("://", StringComparison.Ordinal);
		return separator > 0 && Uri.CheckSchemeName(unprefixed[..separator]);
	}

	private static bool HoldsADotSegment(string path)
	{
		string decoded = path;
		for (int decodings = 0; ; decodings++)
		{
			foreach (string segment in decoded.Split('/', '\\'))
			{
				ReadOnlySpan<char> name = segment;
				int end = name.IndexOfAny(_segmentEnds);
				name = TrimBlanks(end < 0 ? name : name[..end]);
				if (name is "." or "..")
				{
					return true;
				}
			}

			string next = Uri.UnescapeDataString(decoded);
			if (string.Equals(next, decoded, StringComparison.Ordinal))
			{
				return false;
			}

			// What a further decoding would show is not known, so the path is not passed.
			if (decodings == MAX_DECODINGS)
			{
				return true;
			}

			decoded = next;
		}
	}

	// Some servers drop white space and control characters around a segment, so that "..%20" or "..%00" reaches the parent there.
	private static ReadOnlySpan<char> TrimBlanks(ReadOnlySpan<char> name)
	{
		while (name.Length > 0 && (char.IsWhiteSpace(name[0]) || char.IsControl(name[0])))
		{
			name = name[1..];
		}

		while (name.Length > 0 && (char.IsWhiteSpace(name[^1]) || char.IsControl(name[^1])))
		{
			name = name[..^1];
		}

		return name;
	}
}
