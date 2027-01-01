// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// A secret decoder that reads files, for the scheme <c>file</c>: the credential <c>secret:file:device-password</c> stands for the text of the file <c>device-password</c> in the directory the decoder was given. A host adds it
/// with <see cref="SampleBuilderExtensions.AddSampleFileSecrets"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>This is a sample, and what a decoder may read is a decision of the host.</b> The reference is the <i>name</i> of a file in one directory, never a path. A reference with a path separator (either of the two), a rooted path,
/// <c>.</c> or <c>..</c>, a control character or a character that is not valid in a file name is answered with <see langword="null"/> without touching the file system, so it never throws for a bad name and never says where it
/// looked. A file that does not exist, or whose directory does not exist, is answered with <see langword="null"/> too, and so is a file that holds nothing but a line break.
/// </para>
/// <para>
/// <b>The text.</b> The file is read as UTF-8 text, asynchronously, with the token of the call; a byte order mark is skipped and bytes that are not UTF-8 are a failure, because a replacement character would be a wrong secret
/// that nothing reports. Exactly one final line break (<c>\r\n</c> or <c>\n</c>) is removed, because the client uses the value as it is and an editor or <c>echo</c> adds one; anything else, a second line break or a space included, stays,
/// and the client refuses a value with a line break in it.
/// </para>
/// <para>
/// <b>Failures.</b> Any other failure to read (a directory that is named like the reference, a file that cannot be opened) is an <see cref="IOException"/> with the fixed text <see cref="READ_FAILED_MESSAGE"/> and no inner exception,
/// because the message of the exception of the file system holds the whole path, and the path holds the reference. The client replaces it with fixed text of its own. The decoder never logs or prints the reference or the value.
/// It is sealed and holds nothing but the directory, so it is safe for concurrent calls.
/// </para>
/// <para>
/// <b>Symbolic links.</b> A file that is a symbolic link is answered with <see langword="null"/> whatever it points to, so a link cannot be used to read a file outside the directory. The check looks at the link
/// (<see cref="FileSystemInfo.LinkTarget"/>) and then reads the file, so it is not atomic: a link put in place between the two is not caught. It does not detect a hard link, and the directory itself, as the host
/// gave it, is trusted, links in its own path included. A host that needs more opens the file in a way that refuses links, or keeps the secrets where no one else can write.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed class FileSecretDecoder : ISecretDecoder
{
	/// <summary>The scheme of the decoder: <c>secret:file:&lt;name&gt;</c>.</summary>
	public const string SCHEME_NAME = "file";

	/// <summary>The message of the exception that a failure to read throws. It quotes neither the reference nor the path.</summary>
	public const string READ_FAILED_MESSAGE = "The secret file could not be read.";

	// The characters that no name may hold: both separators on every platform (a backslash is a valid name on Linux, but it is a separator elsewhere), what the platform refuses in a name, and every control character.
	private static readonly SearchValues<char> _notInAName = SearchValues.Create([.. "/\\", .. Path.GetInvalidFileNameChars(), .. Enumerable.Range(0, 0xA0).Select(static code => (char)code).Where(char.IsControl)]);

	// Strict, so that a file that is not UTF-8 fails and is not read with replacement characters; the byte order mark is skipped by the caller.
	private static readonly UTF8Encoding _utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	private readonly string _directory;

	/// <summary>Initializes a new instance of the <see cref="FileSecretDecoder"/> class.</summary>
	/// <param name="directory">The directory whose files can be read by name. A relative path is resolved against the current directory now. The directory is not checked: a directory that does not exist reads as a missing file.</param>
	/// <exception cref="ArgumentException"><paramref name="directory"/> is <see langword="null"/>, empty or white space, or is not a path.</exception>
	public FileSecretDecoder(string directory)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(directory);

		_directory = Path.GetFullPath(directory);
	}

	/// <inheritdoc/>
	public string Scheme => SCHEME_NAME;

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="reference"/> is <see langword="null"/>.</exception>
	/// <exception cref="IOException">The file exists and cannot be read, is not UTF-8 text, or is not a file; the message is <see cref="READ_FAILED_MESSAGE"/> and quotes nothing.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	public async ValueTask<string?> DecodeAsync(string reference, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(reference);

		cancellationToken.ThrowIfCancellationRequested();

		if (!IsFileName(reference))
		{
			return null;
		}

		string path = Path.Combine(_directory, reference);
		try
		{
			if (new FileInfo(path).LinkTarget is not null)
			{
				return null;
			}

			byte[] bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
			return WithoutOneFinalLineBreak(_utf8.GetString(WithoutByteOrderMark(bytes)));
		}
		catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
		{
			return null;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or DecoderFallbackException)
		{
			// The text and the stack of these exceptions hold the path, which holds the reference.
			throw new IOException(READ_FAILED_MESSAGE);
		}
	}

	private static bool IsFileName(string name) =>
		name.Length > 0 && name is not ("." or "..") && name.AsSpan().IndexOfAny(_notInAName) < 0 && !Path.IsPathRooted(name);

	private static ReadOnlySpan<byte> WithoutByteOrderMark(byte[] bytes)
	{
		ReadOnlySpan<byte> content = bytes;
		ReadOnlySpan<byte> mark = Encoding.UTF8.Preamble;
		return content.StartsWith(mark) ? content[mark.Length..] : content;
	}

	// Null for nothing, so that a file that holds only a line break is an unknown reference and not an empty secret.
	private static string? WithoutOneFinalLineBreak(string text)
	{
		ReadOnlySpan<char> value = text;
		if (value.EndsWith("\r\n", StringComparison.Ordinal))
		{
			value = value[..^2];
		}
		else if (value.EndsWith("\n", StringComparison.Ordinal))
		{
			value = value[..^1];
		}

		return value.IsEmpty ? null : value.ToString();
	}
}
