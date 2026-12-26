// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>
/// A store file of JSON lines under a header, as <c>docs/dev/ssh/key-formats.md</c> describes it: it is read and checked
/// as a whole, and changed under a lock by writing a new file over it.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
/// <typeparam name="TEntry">What one line holds.</typeparam>
/// <param name="path">The path of the file.</param>
/// <param name="format">The name the header carries.</param>
/// <param name="parse">
/// Reads an entry from its object and line number; it throws <see cref="FormatException"/> for a member that does not fit.
/// </param>
/// <param name="options">The size limit and whether the modes of the file are checked.</param>
internal sealed class SshStoreFile<TEntry>(string path, string format, Func<JsonElement, int, TEntry> parse, SshKeyStoreOptions options)
{
	private const int MAXIMUM_LINE = 65536;
	private const int VERSION = 1;

	private readonly string _path = Path.GetFullPath(path);

	private readonly int _maximum = options.MaximumFileSize > 0
		? options.MaximumFileSize
		: throw new ArgumentOutOfRangeException(nameof(options), "The maximum file size is positive.");

	private readonly bool _checkPermissions = options.CheckPermissions;

	/// <summary>Reads the file; a file that is not there holds no entries.</summary>
	/// <exception cref="SshKeyException">Thrown when the file cannot be read completely or is refused.</exception>
	public async Task<List<(ReadOnlyMemory<byte> Line, TEntry Entry)>> ReadAsync(CancellationToken cancellationToken)
	{
		ArrayBufferWriter<byte>? content;

		try
		{
			FileStream stream = await SshOwnerOnlyFile.RetryAsync(
				() => new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete),
				cancellationToken).ConfigureAwait(false);

			await using (stream.ConfigureAwait(false))
			{
				RequireProtected(stream);
				content = await SshOwnerOnlyFile.ReadBoundedAsync(stream, _maximum, cancellationToken).ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
		{
			return [];
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			throw new SshKeyException($"'{_path}' cannot be read.", exception);
		}

		return content is null ? throw TooLarge($"'{_path}' is larger than") : Parse(content.WrittenMemory);
	}

	/// <summary>Gets the content of a file with these entries.</summary>
	/// <exception cref="SshKeyException">Thrown when the content would be larger than the file may be.</exception>
	public ReadOnlyMemory<byte> Content(IReadOnlyList<(ReadOnlyMemory<byte> Line, TEntry Entry)> entries)
	{
		ArrayBufferWriter<byte> content = new();
		content.Write(Line(writer =>
		{
			writer.WriteString("format", format);
			writer.WriteNumber("version", VERSION);
		}).Span);
		content.Write("\n"u8);

		foreach ((ReadOnlyMemory<byte> line, TEntry _) in entries)
		{
			content.Write(line.Span);
			content.Write("\n"u8);
		}

		// A file that grew past the limit would not be read again.
		return content.WrittenCount <= _maximum ? content.WrittenMemory : throw TooLarge($"The change would make '{_path}' larger than");
	}

	/// <summary>Applies a change under the lock of the file. Nothing is written when the change says it made none.</summary>
	/// <exception cref="SshKeyException">Thrown when the file cannot be read or written, or is refused.</exception>
	public async Task<bool> UpdateAsync(Func<List<(ReadOnlyMemory<byte> Line, TEntry Entry)>, bool> change, CancellationToken cancellationToken)
	{
		try
		{
			FileStream gate = await SshOwnerOnlyFile.RetryAsync(
				() => SshOwnerOnlyFile.Open(_path + ".lock", FileMode.OpenOrCreate, FileShare.None),
				cancellationToken).ConfigureAwait(false);

			await using (gate.ConfigureAwait(false))
			{
				List<(ReadOnlyMemory<byte> Line, TEntry Entry)> entries = await ReadAsync(cancellationToken).ConfigureAwait(false);

				if (!change(entries))
				{
					return false;
				}

				await SshOwnerOnlyFile.ReplaceAsync(_path, Content(entries), cancellationToken).ConfigureAwait(false);

				return true;
			}
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			throw new SshKeyException($"'{_path}' cannot be changed.", exception);
		}
	}

	/// <summary>Writes one line: an object with the members the delegate writes.</summary>
	/// <exception cref="ArgumentException">Thrown when the line would be longer than the format allows.</exception>
	public static ReadOnlyMemory<byte> Line(Action<Utf8JsonWriter> members)
	{
		ArrayBufferWriter<byte> buffer = new();

		// The file is not embedded in HTML, so base64 and names stay readable.
		using (Utf8JsonWriter writer = new(buffer, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
		{
			writer.WriteStartObject();
			members(writer);
			writer.WriteEndObject();
		}

		return buffer.WrittenCount <= MAXIMUM_LINE
			? buffer.WrittenMemory
			: throw new ArgumentException($"The entry needs a line of {buffer.WrittenCount} bytes; a line has at most {MAXIMUM_LINE}.");
	}

	/// <summary>Reads the entries of the content of a file.</summary>
	/// <exception cref="SshKeyException">Thrown when the content does not follow the format.</exception>
	public List<(ReadOnlyMemory<byte> Line, TEntry Entry)> Parse(ReadOnlyMemory<byte> content)
	{
		List<(ReadOnlyMemory<byte> Line, TEntry Entry)> entries = [];
		ReadOnlyMemory<byte> rest = content;
		int number = 0;

		do
		{
			number++;
			int end = rest.Span.IndexOf((byte)'\n');
			ReadOnlyMemory<byte> line = end < 0 ? rest : rest[..end];
			rest = end < 0 ? default : rest[(end + 1)..];

			if (!line.IsEmpty && line.Span[^1] == '\r')
			{
				line = line[..^1];
			}

			if (line.Length > MAXIMUM_LINE)
			{
				throw Refused(number, "is longer than the format allows", SshKeyFailure.LimitExceeded);
			}

			try
			{
				if (!Utf8.IsValid(line.Span))
				{
					throw new FormatException("is not UTF-8");
				}

				using JsonDocument document = JsonDocument.Parse(line, new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = 4 });

				if (number == 1)
				{
					Header(document.RootElement);
				}
				else
				{
					entries.Add((line, parse(document.RootElement, number)));
				}
			}
			catch (Exception exception) when (exception is JsonException or InvalidOperationException)
			{
				// JsonElement throws the second for a value of another kind and for half a surrogate pair.
				throw Refused(number, "is not an entry of this format", SshKeyFailure.Malformed, exception);
			}
			catch (FormatException exception)
			{
				throw Refused(number, exception.Message, SshKeyFailure.Malformed, exception);
			}
		}
		while (!rest.IsEmpty);

		return entries;
	}

	private void Header(JsonElement header)
	{
		Dictionary<string, JsonElement> members = SshStoreMembers.Read(header, "format", "version");

		if (SshStoreMembers.Text(members, "format") != format)
		{
			throw new FormatException($"does not name the format '{format}'");
		}

		int version = SshStoreMembers.Required(members, "version").GetInt32();

		if (version > VERSION)
		{
			throw Refused(1, $"names version {version.ToString(CultureInfo.InvariantCulture)}, which a newer library wrote", SshKeyFailure.Unsupported);
		}

		if (version != VERSION)
		{
			throw new FormatException("names a version that does not exist");
		}
	}

	// Others who can write the file can add a key or take a revocation out. The mode is read from the open file.
	private void RequireProtected(FileStream stream)
	{
		if (_checkPermissions
			&& !OperatingSystem.IsWindows()
			&& (File.GetUnixFileMode(stream.SafeFileHandle) & (UnixFileMode.GroupWrite | UnixFileMode.OtherWrite)) != 0)
		{
			throw new SshKeyException($"'{_path}' can be written by its group or by others. Take that right away, or turn the check off in the options.")
			{
				Failure = SshKeyFailure.UnsafePermissions,
			};
		}
	}

	private SshKeyException TooLarge(string start) =>
		new($"{start} {_maximum.ToString(CultureInfo.InvariantCulture)} bytes.") { Failure = SshKeyFailure.LimitExceeded };

	private SshKeyException Refused(int number, string reason, SshKeyFailure failure, Exception? inner = null) =>
		new($"Line {number.ToString(CultureInfo.InvariantCulture)} of '{_path}' {reason}.", inner) { Failure = failure };
}
