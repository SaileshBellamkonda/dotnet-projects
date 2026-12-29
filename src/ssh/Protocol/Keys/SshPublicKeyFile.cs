// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Text;

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>A public key file.</summary>
/// <remarks>Specification: RFC 4716 sections 3 and 4.</remarks>
public sealed class SshPublicKeyFile
{
	private const string BEGIN = "---- BEGIN SSH2 PUBLIC KEY ----";
	private const string END = "---- END SSH2 PUBLIC KEY ----";
	private const string COMMENT = "Comment";
	private const int MAXIMUM_LINE = 72;
	private const int BODY_LINE = 70;
	private const int MAXIMUM_TAG = 64;
	private const int MAXIMUM_VALUE = 1024;

	private static readonly SearchValues<char> _base64 = SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/=");

	/// <summary>Gets the key.</summary>
	/// <value>The key of the body.</value>
	public required SshPublicKey Key { get; init; }

	/// <summary>Gets the comment.</summary>
	/// <value>The <c>Comment</c> header without surrounding quotes, or <see langword="null"/>.</value>
	public string? Comment { get; init; }

	/// <summary>Gets the other headers, which are kept when the file is written again.</summary>
	/// <value>Tag and value, in the order of the file.</value>
	public IReadOnlyList<KeyValuePair<string, string>> Headers { get; init; } = [];

	/// <summary>Reads a file from its text.</summary>
	/// <param name="text">The whole file, with CR, LF or CR LF line ends.</param>
	/// <param name="registry">The key types.</param>
	/// <param name="options">The bounds; <see langword="null"/> for the defaults.</param>
	/// <returns>The file.</returns>
	/// <exception cref="SshKeyException">
	/// Thrown when the text is too large or is not a public key file of a known key type.
	/// </exception>
	// Gap EXP-G33.
	public static SshPublicKeyFile Parse(string text, ISshRegistry registry, SshKeyFileOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(text);
		ArgumentNullException.ThrowIfNull(registry);
		int maximum = (options ?? new SshKeyFileOptions()).MaximumFileSize;

		// The count of characters is judged first, so that a huge text is not scanned.
		if (text.Length > maximum || Encoding.UTF8.GetByteCount(text) > maximum)
		{
			throw TooLarge(maximum);
		}

		string[] lines = text.Split(["\r\n", "\r", "\n"], StringSplitOptions.None);
		int last = lines.Length - 1;

		while (last > 0 && lines[last].Length == 0)
		{
			last--;
		}

		if (last < 1 || lines[0] != BEGIN || lines[last] != END)
		{
			throw Malformed("The file does not start and end with the SSH2 public key markers.");
		}

		// Gap KEY-G3.
		if (lines.Any(static line => Encoding.UTF8.GetByteCount(line) > MAXIMUM_LINE))
		{
			throw Malformed("A line is longer than 72 bytes.");
		}

		string? comment = null;
		List<KeyValuePair<string, string>> headers = [];
		int index = 1;

		// A line with a colon is a header; base64 has none (RFC 4716 section 3.3).
		while (index < last && lines[index].Contains(':', StringComparison.Ordinal))
		{
			(string tag, string value) = Header(lines, ref index, last);

			if (comment is null && tag.Equals(COMMENT, StringComparison.OrdinalIgnoreCase))
			{
				comment = value is ['"', .., '"'] ? value[1..^1] : value;
			}
			else
			{
				headers.Add(new KeyValuePair<string, string>(tag, value));
			}
		}

		return new SshPublicKeyFile { Key = Body(lines.AsSpan(index, last - index), registry), Comment = comment, Headers = headers };
	}

	/// <summary>Reads a file from a stream, and no further than the size limit.</summary>
	/// <param name="stream">The stream.</param>
	/// <param name="registry">The key types.</param>
	/// <param name="options">The bounds; <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the file.</returns>
	/// <exception cref="SshKeyException">Thrown when the content is too large or is not a public key file.</exception>
	public static async ValueTask<SshPublicKeyFile> ReadAsync(Stream stream, ISshRegistry registry, SshKeyFileOptions? options = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(stream);
		ArgumentNullException.ThrowIfNull(registry);
		int maximum = (options ?? new SshKeyFileOptions()).MaximumFileSize;
		ArrayBufferWriter<byte> content = await SshOwnerOnlyFile.ReadBoundedAsync(stream, maximum, cancellationToken).ConfigureAwait(false)
			?? throw TooLarge(maximum);

		string text;

		try
		{
			text = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(content.WrittenSpan);
		}
		catch (DecoderFallbackException exception)
		{
			throw new SshKeyException("The file is not UTF-8.", exception) { Failure = SshKeyFailure.Malformed };
		}

		return Parse(text, registry, options);
	}

	/// <summary>Writes the file.</summary>
	/// <returns>The text, with the line ends of the platform and no line over 72 bytes.</returns>
	/// <exception cref="InvalidOperationException">
	/// Thrown when a header cannot be written: a tag that is empty, over 64 bytes or not printable ASCII, or a value that
	/// holds a line end or is over 1024 bytes.
	/// </exception>
	public string Write()
	{
		StringBuilder text = new();
		text.Append(BEGIN).AppendLine();

		if (Comment is not null)
		{
			// A comment that is itself in quotes gets a second pair, so that reading gives it back.
			WriteHeader(text, COMMENT, Comment is ['"', .., '"'] ? $"\"{Comment}\"" : Comment);
		}

		foreach ((string tag, string value) in Headers)
		{
			WriteHeader(text, tag, value);
		}

		foreach (char[] line in Convert.ToBase64String(Key.Blob.Span).Chunk(BODY_LINE))
		{
			text.Append(line).AppendLine();
		}

		return text.Append(END).AppendLine().ToString();
	}

	private static SshKeyException TooLarge(int maximum) =>
		new($"The file is larger than {maximum} bytes.") { Failure = SshKeyFailure.LimitExceeded };

	private static SshKeyException Malformed(string message, Exception? inner = null) =>
		new(message, inner) { Failure = SshKeyFailure.Malformed };

	private static bool IsTag(string tag) =>
		tag.Length is > 0 and <= MAXIMUM_TAG && !tag.AsSpan().ContainsAnyExceptInRange('!', '~') && !tag.Contains(':', StringComparison.Ordinal);

	private static (string Tag, string Value) Header(string[] lines, ref int index, int last)
	{
		StringBuilder line = new();
		string physical = lines[index++];

		// Only the end of a line in the file continues it, not the end of what has been joined.
		while (physical.EndsWith('\\'))
		{
			if (index >= last)
			{
				throw Malformed("A header line is continued past the end of the headers.");
			}

			line.Append(physical, 0, physical.Length - 1);
			physical = lines[index++];
		}

		string header = line.Append(physical).ToString();
		int colon = header.IndexOf(':', StringComparison.Ordinal);
		string tag = header[..colon];
		string value = header[(colon + 1)..];
		value = value.StartsWith(' ') ? value[1..] : value;

		return IsTag(tag) && Encoding.UTF8.GetByteCount(value) <= MAXIMUM_VALUE
			? (tag, value)
			: throw Malformed("A header has a tag or a value that the format does not allow.");
	}

	private static SshPublicKey Body(ReadOnlySpan<string> lines, ISshRegistry registry)
	{
		StringBuilder body = new();

		foreach (string line in lines)
		{
			if (line.AsSpan().ContainsAnyExcept(_base64))
			{
				throw Malformed("The body is not base64.");
			}

			body.Append(line);
		}

		byte[] blob;

		try
		{
			blob = Convert.FromBase64String(body.ToString());
		}
		catch (FormatException exception)
		{
			throw Malformed("The body is not base64.", exception);
		}

		SshPublicKey key = SshKeyEncoding.ReadPublicKey(blob) ?? throw Malformed("The body is not a public key blob.");

		if (!registry.KeyTypes.TryGet(key.KeyType, out ISshKeyType? type))
		{
			throw new SshKeyException($"The key type '{key.KeyType}' is not known.") { Failure = SshKeyFailure.Unsupported };
		}

		return type.IsValidPublicKey(blob) ? key : throw Malformed($"The body is not a valid '{key.KeyType}' key.");
	}

	private static void WriteHeader(StringBuilder text, string tag, string value)
	{
		if (!IsTag(tag) || value.AsSpan().IndexOfAny('\r', '\n') >= 0 || Encoding.UTF8.GetByteCount(value) > MAXIMUM_VALUE)
		{
			throw new InvalidOperationException($"The header '{tag}' cannot be written in this format.");
		}

		StringBuilder line = new();
		int length = 0;

		// A line that is continued keeps one byte for its backslash, and no character is cut in two.
		foreach (Rune rune in $"{tag}: {value}".EnumerateRunes())
		{
			if (length + rune.Utf8SequenceLength > MAXIMUM_LINE - 1)
			{
				text.Append(line).Append('\\').AppendLine();
				line.Clear();
				length = 0;
			}

			line.Append(rune.ToString());
			length += rune.Utf8SequenceLength;
		}

		text.Append(line);

		// A value that ends in a backslash would continue into the next line, so it is followed by an empty one.
		if (value.EndsWith('\\'))
		{
			text.Append('\\').AppendLine();
		}

		text.AppendLine();
	}
}
