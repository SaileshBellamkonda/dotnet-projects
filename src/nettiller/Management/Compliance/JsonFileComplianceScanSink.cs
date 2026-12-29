// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// A sink that writes one JSON file for each idempotency key into a directory, and replaces the file when the key comes again.
/// </summary>
/// <remarks>
/// <para>
/// The key is the name of the file, so it holds only ASCII letters, digits, <c>.</c>, <c>_</c> and <c>-</c>, starts with a letter or a digit and has at most
/// <see cref="MAX_KEY_LENGTH"/> characters. On a file system that ignores case, keys that differ only in case share a file.
/// </para>
/// <para>
/// A file holds redacted configuration lines. The directory and the files that the sink creates are open to their owner only, except on Windows, where they take
/// the rights of the directory above.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed class JsonFileComplianceScanSink : IComplianceScanSink
{
	/// <summary>The longest key the sink takes.</summary>
	public const int MAX_KEY_LENGTH = 200;

	private const string WRITE_FAILED_MESSAGE = "The compliance report could not be written.";

	// Windows opens these as devices, whatever follows the first dot.
	private static readonly HashSet<string> _deviceNames = new(StringComparer.OrdinalIgnoreCase)
	{
		"CON", "PRN", "AUX", "NUL", "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
		"LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
	};

	private readonly string _directory;

	private readonly ILogger _logger;

	/// <summary>Initializes a new instance of the <see cref="JsonFileComplianceScanSink"/> class.</summary>
	/// <param name="directory">The absolute path of the directory of the files. It is created when the first file is written.</param>
	/// <param name="logger">The logger, or <see langword="null"/> for none.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="directory"/> is blank or not an absolute path.</exception>
	public JsonFileComplianceScanSink(string directory, ILogger<JsonFileComplianceScanSink>? logger = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(directory);
		if (!Path.IsPathFullyQualified(directory))
		{
			throw new ArgumentException("The directory of the compliance reports must be an absolute path.", nameof(directory));
		}

		_directory = directory;
		_logger = logger ?? NullLogger<JsonFileComplianceScanSink>.Instance;
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentException">Thrown when the key cannot be a file name, or both results are <see langword="null"/>.</exception>
	/// <exception cref="IOException">Thrown with fixed text when the file cannot be written.</exception>
	public async Task PublishAsync(ComplianceDeviceReport? deviceReport, ConfigDrift? drift, string idempotencyKey, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(idempotencyKey);
		if (!IsFileName(idempotencyKey))
		{
			throw new ArgumentException("The idempotency key cannot be the name of a file.", nameof(idempotencyKey));
		}

		if (deviceReport is null && drift is null)
		{
			throw new ArgumentException("A result holds a device report, a drift or both.", nameof(deviceReport));
		}

		cancellationToken.ThrowIfCancellationRequested();

		byte[] content = JsonSerializer.SerializeToUtf8Bytes(
			new ComplianceScanDocument(idempotencyKey, deviceReport, drift), ComplianceScanJsonContext.Default.ComplianceScanDocument);

		// The file is written under another name and then moved, so that a reader never sees half of it.
		string target = Path.Combine(_directory, idempotencyKey + ".json");
		string written = Path.Combine(_directory, "." + Path.GetRandomFileName() + ".tmp");
		try
		{
			await WriteAsync(written, content, cancellationToken).ConfigureAwait(false);
			File.Move(written, target, overwrite: true);
		}
		catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or NotSupportedException)
		{
			// The message of the file system ends with the path.
			throw new IOException(WRITE_FAILED_MESSAGE);
		}
		finally
		{
			Delete(written);
		}

		ComplianceLog.ReportWritten(_logger, idempotencyKey);
	}

	private static bool IsFileName(string key) =>
		key.Length is > 0 and <= MAX_KEY_LENGTH
		&& char.IsAsciiLetterOrDigit(key[0])
		&& key.All(static character => char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-')
		&& !_deviceNames.Contains(key.Split('.')[0]);

	// The move has taken the file away unless something failed.
	private static void Delete(string path)
	{
		try
		{
			File.Delete(path);
		}
		catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
		{
			// What failed before is what the caller is told.
		}
	}

	private async Task WriteAsync(string path, byte[] content, CancellationToken cancellationToken)
	{
		FileStreamOptions options = new() { Mode = FileMode.CreateNew, Access = FileAccess.Write, Options = FileOptions.Asynchronous };
		if (OperatingSystem.IsWindows())
		{
			_ = Directory.CreateDirectory(_directory);
		}
		else
		{
			_ = Directory.CreateDirectory(_directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
			options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
		}

		FileStream stream = new(path, options);
		await using (stream.ConfigureAwait(false))
		{
			await stream.WriteAsync(content, cancellationToken).ConfigureAwait(false);
		}
	}
}

/// <summary>
/// What a file of <see cref="JsonFileComplianceScanSink"/> holds.
/// </summary>
/// <param name="IdempotencyKey">The key of the result.</param>
/// <param name="Report">The compliance results, or <see langword="null"/>.</param>
/// <param name="Drift">The drift, or <see langword="null"/>.</param>
internal sealed record ComplianceScanDocument(string IdempotencyKey, ComplianceDeviceReport? Report, ConfigDrift? Drift);

/// <summary>
/// The source generated shape of the files of the sink.
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true, WriteIndented = true)]
[JsonSerializable(typeof(ComplianceScanDocument))]
internal sealed partial class ComplianceScanJsonContext : JsonSerializerContext;
