// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// A lifecycle source that reads a JSON or CSV file below a root directory.
/// </summary>
/// <remarks>
/// <para>
/// The JSON form is an array of objects and the CSV form a header row followed by one row per model. The members and columns are <c>manufacturer</c>, <c>model</c>, <c>partNumber</c>, <c>endOfSale</c>,
/// <c>endOfSoftwareMaintenance</c>, <c>endOfSecurityUpdates</c>, <c>endOfSupport</c> and <c>reference</c>, matched ignoring case; dates are written <c>yyyy-MM-dd</c>. The <see cref="DeviceLifecycleRecord.Source"/>
/// of every record is <see cref="Name"/>.
/// </para>
/// <para>
/// A file that has bad syntax or an unknown member or column, lies outside the root or passes a limit fails the listing with a fixed text that quotes neither a path nor a value. A row without a manufacturer or a model,
/// with a value that cannot be used, or that cannot be read as one row (a CSV row with another number of fields than the header, a JSON item that is not an object) is skipped and reported by its number, counted from 1
/// over the rows of data.
/// </para>
/// <para>
/// The file is confined to <see cref="DeviceLifecycleFileOptions.Root"/> with every link resolved, so give the root a directory that only trusted principals can write. It is read and checked whole before the first
/// record is returned, and read again on every call. The source holds no state and is safe for concurrent calls.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed class FileDeviceLifecycleSource : IDetailedDeviceLifecycleSource
{
	/// <summary>The fixed text of a file that is outside the root, missing or cannot be read.</summary>
	internal const string FILE_UNAVAILABLE_MESSAGE = "The lifecycle file cannot be read: it is outside its root, is not a file or cannot be opened.";

	/// <summary>The fixed text of a file over the size limit.</summary>
	internal const string FILE_TOO_LARGE_MESSAGE = "The lifecycle file is larger than the limit.";

	/// <summary>The fixed text of a file with more rows than the limit.</summary>
	internal const string TOO_MANY_ROWS_MESSAGE = "The lifecycle file has more rows than the limit.";

	/// <summary>The fixed text of a field over the length limit.</summary>
	internal const string FIELD_TOO_LONG_MESSAGE = "A lifecycle field is longer than the limit.";

	/// <summary>The fixed text of a file that is not in the format: bad syntax, or a member or column that is unknown, repeated or required and missing.</summary>
	internal const string INVALID_FILE_MESSAGE = "The lifecycle file is not a valid lifecycle file.";

	private const int MIN_FILE_BYTES = 64;

	private const int MAX_FILE_BYTES = 64 * 1024 * 1024;

	private const int MAX_ROWS = 1_000_000;

	private const int MIN_FIELD_CHARS = 16;

	private const int MAX_FIELD_CHARS = 65_536;

	private readonly DeviceLifecycleFileOptions _options;

	private readonly bool _isJson;

	/// <summary>Initializes a new instance of the <see cref="FileDeviceLifecycleSource"/> class.</summary>
	/// <param name="options">The file, its root and its limits.</param>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The root is not an absolute path, the file name is blank or does not end in <c>.json</c> or <c>.csv</c>, or the name of the source is not valid; the messages do not quote them.</exception>
	/// <exception cref="ArgumentOutOfRangeException">A limit is outside its range (see <see cref="DeviceLifecycleFileOptions"/>).</exception>
	public FileDeviceLifecycleSource(DeviceLifecycleFileOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		if (string.IsNullOrWhiteSpace(options.Root) || options.Root.Contains('\0', StringComparison.Ordinal) || !Path.IsPathFullyQualified(options.Root))
		{
			throw new ArgumentException("The lifecycle root must be an absolute path.", nameof(options));
		}

		ArgumentException.ThrowIfNullOrWhiteSpace(options.Path, nameof(options));

		string extension = Path.GetExtension(options.Path);
		_isJson = string.Equals(extension, ".json", StringComparison.OrdinalIgnoreCase);
		if (!_isJson && !string.Equals(extension, ".csv", StringComparison.OrdinalIgnoreCase))
		{
			throw new ArgumentException("The lifecycle file name must end in .json or .csv.", nameof(options));
		}

		if (!FeatureNames.IsValidName(options.Name))
		{
			throw new ArgumentException("The name of a lifecycle source has 1 to 64 letters, digits, dots, hyphens or underscores.", nameof(options));
		}

		ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxFileBytes, MIN_FILE_BYTES, nameof(options));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(options.MaxFileBytes, MAX_FILE_BYTES, nameof(options));
		ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxRows, 1, nameof(options));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(options.MaxRows, MAX_ROWS, nameof(options));
		ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxFieldChars, MIN_FIELD_CHARS, nameof(options));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(options.MaxFieldChars, MAX_FIELD_CHARS, nameof(options));

		_options = options;
	}

	/// <inheritdoc/>
	public string Name => _options.Name;

	/// <inheritdoc/>
	/// <exception cref="IOException">The file is outside the root or cannot be read; the message is fixed text.</exception>
	/// <exception cref="InvalidDataException">The file is over a limit or is not valid; the message is fixed text. Nothing was yielded.</exception>
	public async IAsyncEnumerable<DeviceLifecycleRecord> ListAsync([EnumeratorCancellation] CancellationToken cancellationToken)
	{
		LifecycleListing listing = await ListDetailedAsync(cancellationToken).ConfigureAwait(false);
		foreach (DeviceLifecycleRecord record in listing.Records)
		{
			cancellationToken.ThrowIfCancellationRequested();

			yield return record;
		}
	}

	/// <inheritdoc/>
	/// <exception cref="IOException">The file is outside the root or cannot be read; the message is fixed text.</exception>
	/// <exception cref="InvalidDataException">The file is over a limit or is not valid; the message is fixed text.</exception>
	public async Task<LifecycleListing> ListDetailedAsync(CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		ReadOnlyMemory<byte> content = await ReadAsync(cancellationToken).ConfigureAwait(false);
		if (content.Span.StartsWith(Encoding.UTF8.Preamble))
		{
			content = content[Encoding.UTF8.Preamble.Length..];
		}

		LifecycleFileRows rows = new(Name, _options);
		if (content.Span.IndexOfAnyExcept("\t\n\r "u8) >= 0)
		{
			if (_isJson)
			{
				LifecycleFileJson.Read(content, rows, cancellationToken);
			}
			else
			{
				LifecycleFileCsv.Read(content, rows, cancellationToken);
			}
		}

		return rows.ToListing();
	}

	private FileStream Open()
	{
		try
		{
			if (LifecycleFilePathGuard.ResolveFile(_options.Root, _options.Path) is { } path)
			{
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
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
		{
			// The reason is left out on purpose: which of these it was would tell a caller what exists outside the root.
		}

		throw new IOException(FILE_UNAVAILABLE_MESSAGE);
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

			// Only the length that was checked is read, so a file that grows meanwhile cannot get past the limit.
			byte[] content = new byte[length];
			int read = await stream.ReadAtLeastAsync(content, content.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
			return content.AsMemory(0, read);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
		{
			// The message of a failed read can end with the path of the file.
			throw new IOException(FILE_UNAVAILABLE_MESSAGE);
		}
	}
}
