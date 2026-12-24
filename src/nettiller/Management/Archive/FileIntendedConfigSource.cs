// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// Reads intended configurations from files below a root directory, one file for each device.
/// </summary>
/// <remarks>
/// <para>
/// The file of a device is <c>&lt;device key&gt;.cfg</c> directly below the root, else <c>&lt;name&gt;.cfg</c>. A key or a name that is not a plain file name, for
/// example one with a directory separator, is never used as a path and has no file.
/// </para>
/// <para>
/// A link is followed only to a file below the root. The files are UTF-8, with or without a byte order mark. The operator owns the directory: the confinement does
/// not protect against someone who changes it while a file is read.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed class FileIntendedConfigSource : IIntendedConfigSource
{
	/// <summary>The largest file that is read when the constructor is given no other limit: 4 MiB.</summary>
	public const int DEFAULT_MAX_FILE_BYTES = 4 * 1024 * 1024;

	private const int MAX_LINK_HOPS = 32;

	private const string EXTENSION = ".cfg";

	// Fixed texts: the reason of a failure and the path would tell a caller what exists on the host.
	private const string UNAVAILABLE_MESSAGE = "The intended configuration cannot be read.";

	private const string TOO_LARGE_MESSAGE = "The intended configuration is larger than the size limit.";

	private const string NOT_TEXT_MESSAGE = "The intended configuration is not UTF-8 text.";

	private static readonly UTF8Encoding _utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	private readonly string _rootDirectory;

	private readonly int _maxFileBytes;

	/// <summary>Initializes a new instance of the <see cref="FileIntendedConfigSource"/> class.</summary>
	/// <param name="rootDirectory">The absolute path of the directory that holds the files. It is looked at when a file is read.</param>
	/// <param name="maxFileBytes">The largest file that is read, in bytes.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="rootDirectory"/> is blank or not an absolute path.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxFileBytes"/> is less than one.</exception>
	public FileIntendedConfigSource(string rootDirectory, int maxFileBytes = DEFAULT_MAX_FILE_BYTES)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(rootDirectory);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxFileBytes);
		if (!Path.IsPathFullyQualified(rootDirectory))
		{
			throw new ArgumentException("The root of the intended configurations must be an absolute path.", nameof(rootDirectory));
		}

		_rootDirectory = rootDirectory;
		_maxFileBytes = maxFileBytes;
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="current"/> is <see langword="null"/>.</exception>
	/// <exception cref="IOException">
	/// Thrown with fixed text when the root does not exist, a link leaves the root or leads nowhere, or the file cannot be read.
	/// </exception>
	/// <exception cref="InvalidDataException">Thrown with fixed text when the file is larger than the limit or is not UTF-8 text.</exception>
	public async Task<string?> GetAsync(ConfigArchiveEntry current, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(current);
		cancellationToken.ThrowIfCancellationRequested();

		try
		{
			return Find(current.DeviceKey, current.Name) is { } path ? await ReadAsync(path, cancellationToken).ConfigureAwait(false) : null;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
		{
			throw Unavailable();
		}
	}

	private static IOException Unavailable() => new(UNAVAILABLE_MESSAGE);

	private static bool IsFileName([NotNullWhen(true)] string? name) =>
		!string.IsNullOrWhiteSpace(name)
		&& name is not ("." or "..")
		&& name.AsSpan().IndexOfAny('/', '\\', '\0') < 0
		&& name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

	// Resolves every link on the way, so that the place a path leads to can be compared with the root.
	private static string Canonicalize(string fullPath, int hops = 0)
	{
		if (hops > MAX_LINK_HOPS)
		{
			throw Unavailable();
		}

		string current = Path.GetPathRoot(fullPath) ?? string.Empty;
		foreach (string part in fullPath[current.Length..].Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
		{
			string next = Path.Combine(current, part);
			FileSystemInfo info = Directory.Exists(next) ? new DirectoryInfo(next) : new FileInfo(next);
			if (info.LinkTarget is not null)
			{
				FileSystemInfo target = info.ResolveLinkTarget(returnFinalTarget: true) ?? throw Unavailable();
				next = Canonicalize(target.FullName, hops + 1);
			}

			current = next;
		}

		return current;
	}

	private static bool IsBelow(string root, string path) =>
		path.StartsWith(
			Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar,
			OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

	// The full path of the file of the device, with its links resolved, or null when it has none.
	private string? Find(string deviceKey, string? deviceName)
	{
		string root = Canonicalize(Path.GetFullPath(_rootDirectory));
		if (!Directory.Exists(root))
		{
			throw Unavailable();
		}

		foreach (string? name in (ReadOnlySpan<string?>)[deviceKey, deviceName])
		{
			if (!IsFileName(name))
			{
				continue;
			}

			string path = Path.Combine(root, name + EXTENSION);
			if (new FileInfo(path).LinkTarget is not null)
			{
				string target = Canonicalize(path);
				return IsBelow(root, target) && File.Exists(target) ? target : throw Unavailable();
			}

			if (File.Exists(path))
			{
				return path;
			}

			if (Directory.Exists(path))
			{
				throw Unavailable();
			}
		}

		return null;
	}

	private async Task<string> ReadAsync(string path, CancellationToken cancellationToken)
	{
		using FileStream stream = new(
			path,
			new FileStreamOptions
			{
				Mode = FileMode.Open,
				Access = FileAccess.Read,
				Share = FileShare.Read,
				Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
				BufferSize = 0,
			});

		long length = stream.Length;
		if (length > _maxFileBytes)
		{
			throw new InvalidDataException(TOO_LARGE_MESSAGE);
		}

		// Only the length that was checked is read, so a file that grows meanwhile cannot get past the limit.
		byte[] content = new byte[length];
		int read = await stream.ReadAtLeastAsync(content, content.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);

		ReadOnlySpan<byte> bytes = content.AsSpan(0, read);
		if (bytes.StartsWith(Encoding.UTF8.Preamble))
		{
			bytes = bytes[Encoding.UTF8.Preamble.Length..];
		}

		try
		{
			return _utf8.GetString(bytes);
		}
		catch (DecoderFallbackException)
		{
			throw new InvalidDataException(NOT_TEXT_MESSAGE);
		}
	}
}
