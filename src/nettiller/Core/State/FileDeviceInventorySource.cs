// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// An <see cref="IDeviceInventorySource"/> that lists the devices of one JSON or CSV file, which is confined to a root directory, bounded in size, and refused whole when anything in it is not valid.
/// </summary>
/// <remarks>
/// <para>
/// <b>Format.</b> The extension of <see cref="DeviceInventoryFileOptions.Path"/> decides: <c>.json</c> is an array of objects, <c>.csv</c> is a header row and one row per device. Both formats have the fields of
/// <see cref="DeviceInventoryEntry"/> and nothing else: <c>name</c> and <c>host</c> are required, <c>port</c>, <c>deviceType</c>, <c>credentialDomain</c> and <c>deviceKey</c> are optional, and the attributes are an
/// <c>attributes</c> object in JSON and <c>attributes.&lt;key&gt;</c> columns in CSV. A member or column that is not part of the format is refused, so a secret put in the file by mistake is an error and is never read: the format
/// has no place for a password, a key or a token, and the credential domain is a name. Names must be unique, ignoring case. An empty file (nothing, white space or a byte order mark), an empty JSON array and a CSV file with
/// only a header are inventories without entries. The file is UTF-8, with or without a byte order mark. JSON allows no comment, no trailing comma and no repeated member, and nests no deeper than the array, an entry
/// and its attributes; CSV follows RFC 4180 (see the NetTiller documentation for both).
/// </para>
/// <para>
/// <b>Confinement.</b> The file is resolved through the same guard as the local files of a file transfer: the path may not contain <c>..</c> segments, null characters, UNC or device forms, and the canonical path of the file,
/// with every symbolic link and junction resolved, must be strictly below the canonical root. A link that leaves the root, an absolute path outside it, a directory, a missing file and a file that cannot be opened are all refused
/// with the same <see cref="IOException"/> of fixed text, which does not say which. The guard is a check followed by an open: it cannot stop another process from swapping a directory for a link in between, so give the root
/// to a directory that only trusted principals can write.
/// </para>
/// <para>
/// <b>Limits and errors.</b> A file larger than <see cref="DeviceInventoryFileOptions.MaxFileBytes"/> is not read (the size is taken from the open file), and more than <see cref="DeviceInventoryFileOptions.MaxEntries"/> entries or a
/// field longer than <see cref="DeviceInventoryFileOptions.MaxFieldChars"/> characters is refused. The file is read and checked whole before the first entry is returned, so a consumer never holds part of an inventory: a refusal
/// is thrown from the first step of the enumeration, and nothing was yielded. Every refusal other than an unavailable file is an <see cref="InvalidDataException"/>. All messages are fixed text; none quotes the file, a path, a member
/// name or a value, and no exception keeps an inner exception that could.
/// </para>
/// <para>
/// The file is read again on every call, so a replaced file is picked up by the next listing. The source holds no state and is safe for concurrent calls.
/// </para>
/// <para>
/// <b>Opt-in.</b> The source is not a default group: it needs a root and a path, so <c>AddNetTiller</c> and <c>RemoveDefaults</c> neither add nor remove it, and it is absent from the inventory source registry and from the feature catalog
/// until <see cref="NetTillerStateBuilderExtensions"/> adds it with <c>AddInventorySource</c>.
/// </para>
/// </remarks>
public sealed class FileDeviceInventorySource : IDeviceInventorySource
{
	/// <summary>The fixed text of a file that cannot be used: outside the root, not a file, missing, or not openable.</summary>
	internal const string FILE_UNAVAILABLE_MESSAGE = "The inventory file cannot be read. It must be a file below the inventory root that this process may open.";

	/// <summary>The fixed text of a file over the size limit.</summary>
	internal const string FILE_TOO_LARGE_MESSAGE = "The inventory file is larger than the size limit.";

	/// <summary>The fixed text of a JSON file that does not parse.</summary>
	internal const string NOT_VALID_JSON_MESSAGE = "The inventory file is not valid JSON.";

	/// <summary>The fixed text of a CSV file that does not parse.</summary>
	internal const string NOT_VALID_CSV_MESSAGE = "The inventory file is not valid CSV.";

	/// <summary>The fixed text of a file that parses but does not have the shape of the format.</summary>
	internal const string WRONG_SHAPE_MESSAGE = "The inventory file does not have the documented shape. Its members or columns and the types of its values are fixed.";

	/// <summary>The fixed text of an entry that is not valid.</summary>
	internal const string ENTRY_INVALID_MESSAGE = "An inventory entry is not valid. It needs a name and a host; no identifying field may be blank, padded with white space or hold a control character; a port is from 1 to 65535; a device key has at most 512 characters.";

	/// <summary>The fixed text of a file with more entries than the limit.</summary>
	internal const string TOO_MANY_ENTRIES_MESSAGE = "The inventory file has more entries than the limit.";

	/// <summary>The fixed text of a field over the length limit.</summary>
	internal const string FIELD_TOO_LONG_MESSAGE = "An inventory field is longer than the limit.";

	/// <summary>The fixed text of a name that appears twice.</summary>
	internal const string DUPLICATE_NAME_MESSAGE = "Two inventory entries have the same name. Names are compared ignoring case.";

	private const int MIN_FILE_BYTES = 64;

	private const int MAX_FILE_BYTES = 64 * 1024 * 1024;

	private const int MAX_ENTRIES = 1_000_000;

	private const int MIN_FIELD_CHARS = 16;

	private const int MAX_FIELD_CHARS = 65_536;

	private readonly DeviceInventoryFileOptions _options;

	private readonly InventoryLimits _limits;

	private readonly bool _isJson;

	/// <summary>Initializes a new instance of the <see cref="FileDeviceInventorySource"/> class.</summary>
	/// <param name="options">The file, its root and its limits.</param>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The root is not an absolute path, the file name is blank or does not end in <c>.json</c> or <c>.csv</c>, or the name of the source is not valid; the messages do not quote them.</exception>
	/// <exception cref="ArgumentOutOfRangeException">A limit is outside its range (see <see cref="DeviceInventoryFileOptions"/>).</exception>
	/// <remarks>Nothing is read yet: the root and the file are looked at when a listing starts, so the file may be created after the source.</remarks>
	public FileDeviceInventorySource(DeviceInventoryFileOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		if (string.IsNullOrWhiteSpace(options.Root) || options.Root.Contains('\0', StringComparison.Ordinal) || !Path.IsPathFullyQualified(options.Root))
		{
			throw new ArgumentException("The inventory root must be an absolute path.", nameof(options));
		}

		ArgumentException.ThrowIfNullOrWhiteSpace(options.Path, nameof(options));

		string extension = Path.GetExtension(options.Path);
		_isJson = string.Equals(extension, ".json", StringComparison.OrdinalIgnoreCase);
		if (!_isJson && !string.Equals(extension, ".csv", StringComparison.OrdinalIgnoreCase))
		{
			throw new ArgumentException("The inventory file name must end in .json or .csv.", nameof(options));
		}

		if (!FeatureNames.IsValidName(options.Name))
		{
			throw new ArgumentException("The name of an inventory source has 1 to 64 letters, digits, dots, hyphens or underscores.", nameof(options));
		}

		ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxFileBytes, MIN_FILE_BYTES, nameof(options));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(options.MaxFileBytes, MAX_FILE_BYTES, nameof(options));
		ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxEntries, 1, nameof(options));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(options.MaxEntries, MAX_ENTRIES, nameof(options));
		ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxFieldChars, MIN_FIELD_CHARS, nameof(options));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(options.MaxFieldChars, MAX_FIELD_CHARS, nameof(options));

		_options = options;
		_limits = new InventoryLimits(options.MaxEntries, options.MaxFieldChars);
	}

	/// <inheritdoc/>
	public string Name => _options.Name;

	/// <inheritdoc/>
	/// <exception cref="IOException">The file is outside the root, is not a file, is missing, cannot be opened, or cannot be read once it is open (a network share that drops, a named pipe, which has no length); the message is fixed text.</exception>
	/// <exception cref="InvalidDataException">The file is over a limit or is not valid; the message is fixed text. Nothing was yielded.</exception>
	public async IAsyncEnumerable<DeviceInventoryEntry> ListAsync([EnumeratorCancellation] CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		ReadOnlyMemory<byte> content = await ReadAsync(cancellationToken).ConfigureAwait(false);
		List<DeviceInventoryEntry> entries = _isJson
			? DeviceInventoryJson.Parse(content, _limits, cancellationToken)
			: DeviceInventoryCsv.Parse(content, _limits, cancellationToken);

		foreach (DeviceInventoryEntry entry in entries)
		{
			cancellationToken.ThrowIfCancellationRequested();

			yield return entry;
		}
	}

	private FileStream Open()
	{
		try
		{
			string path = LocalPathGuard.ResolveSourceFile(_options.Root, _options.Path);
			return new FileStream(
				path,
				new FileStreamOptions
				{
					Mode = FileMode.Open,
					Access = FileAccess.Read,
					Share = FileShare.Read,
					Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
					BufferSize = 0,
				});
		}
		catch (Exception ex) when (ex is DeviceFileTransferException or IOException or UnauthorizedAccessException)
		{
			// The reason is left out on purpose: which of these it was would tell a caller what exists outside the root.
			throw new IOException(FILE_UNAVAILABLE_MESSAGE);
		}
	}

	private async Task<ReadOnlyMemory<byte>> ReadAsync(CancellationToken cancellationToken)
	{
		using FileStream stream = Open();

		try
		{
			long length = stream.Length;
			if (length > _options.MaxFileBytes)
			{
				throw new InvalidDataException(FILE_TOO_LARGE_MESSAGE);
			}

			// Only the length that was checked is read, so a file that grows meanwhile cannot get past the limit; one that shrinks gives fewer bytes, which the parser judges as they are.
			byte[] content = new byte[length];
			int read = await stream.ReadAtLeastAsync(content, content.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
			return content.AsMemory(0, read);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
		{
			// A fault after the open has the same fixed text as one at the open: the framework message of a read can end with the path of the file, and a file without a length (a named pipe) is not an inventory file.
			throw new IOException(FILE_UNAVAILABLE_MESSAGE);
		}
	}
}
