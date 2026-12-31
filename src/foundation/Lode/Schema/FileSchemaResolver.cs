// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security;

namespace GoldBull.Lode.Schema;

/// <summary>
/// Loads schemas from files below allowed folders.
/// </summary>
/// <remarks>
/// <para>
/// A path is first checked as written, with <c>..</c> removed, so that one outside the folders is refused without a look
/// at the file system. Symbolic links are then followed and the result is checked again, and that result is what is
/// opened. Whoever can replace files below an allowed folder while a schema is loaded is trusted.
/// </para>
/// </remarks>
public sealed class FileSchemaResolver : ILodeSchemaResolver
{
	/// <summary>The most links that one path may follow.</summary>
	private const int MAX_LINKS = 40;

	private static readonly StringComparison _comparison = ComparisonFor(OperatingSystem.IsWindows(), OperatingSystem.IsMacOS());

	private static readonly char[] _anySeparators = ['/', '\\'];

	private static readonly char[] _separators = [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar];

	private readonly string[] _roots;

	/// <summary>Initializes a resolver.</summary>
	/// <param name="allowedRoots">The full paths of the folders whose files may be read; none allows nothing.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="allowedRoots"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when a folder is not a full path.</exception>
	public FileSchemaResolver(IEnumerable<string> allowedRoots)
	{
		ArgumentNullException.ThrowIfNull(allowedRoots);
		_roots = [.. allowedRoots.Select(static root => Path.IsPathFullyQualified(root)
			? Path.TrimEndingDirectorySeparator(Path.GetFullPath(root))
			: throw new ArgumentException("A folder has to be a full path.", nameof(allowedRoots)))];
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="reference"/> is <see langword="null"/>.</exception>
	public ValueTask<LodeSchemaResolveResult> ResolveAsync(string reference, string? documentSource, int maxBytes, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(reference);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);

		// Opening a file can block, so it runs where the time limit of the caller can leave it.
		return new(Task.Run(() => Resolve(reference, documentSource, maxBytes, cancellationToken), cancellationToken));
	}

	/// <summary>Says whether a reference names what Windows treats as a device or a stream, or writes a name it changes.</summary>
	/// <param name="reference">The reference.</param>
	/// <returns><see langword="true"/> for a reserved name, a colon after the drive or a name that ends in a dot or blank.</returns>
	internal static bool IsUnsafeOnWindows(string reference)
	{
		string[] parts = reference.Split(_anySeparators, StringSplitOptions.RemoveEmptyEntries);
		for (int index = 0; index < parts.Length; index++)
		{
			string part = parts[index];
			bool drive = index == 0 && part.Length == 2 && char.IsAsciiLetter(part[0]) && part[1] == ':';
			if (drive || part is "." or "..")
			{
				continue;
			}

			if (part.Contains(':', StringComparison.Ordinal) || part[^1] is '.' or ' ' || IsDevice(part.Split('.')[0].TrimEnd(' ')))
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>Gets how paths are compared.</summary>
	/// <param name="windows">Whether the system is Windows.</param>
	/// <param name="macOS">Whether the system is macOS.</param>
	/// <returns>
	/// Without case on Windows only. A macOS volume can tell case apart, and there a folder that differs in case alone must
	/// not count as an allowed one, so a path written in another case is refused.
	/// </returns>
	internal static StringComparison ComparisonFor(bool windows, bool macOS)
		=> windows && !macOS ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

	// Windows takes the superscript one, two and three for digits of a device name too.
	private static bool IsDeviceNumber(char value)
		=> char.IsAsciiDigit(value) || value is '\u00b9' or '\u00b2' or '\u00b3';

	private static bool IsDevice(string name)
		=> name.ToUpperInvariant() switch
		{
			"CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" => true,
			['C', 'O', 'M', var digit] => IsDeviceNumber(digit),
			['L', 'P', 'T', var digit] => IsDeviceNumber(digit),
			_ => false,
		};

	private LodeSchemaResolveResult Resolve(string reference, string? documentSource, int maxBytes, CancellationToken cancellationToken)
	{
		if (_roots.Length == 0
			|| reference.Contains('\0', StringComparison.Ordinal)
			|| reference.Contains("://", StringComparison.Ordinal)
			|| reference.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
			|| (OperatingSystem.IsWindows() && IsUnsafeOnWindows(reference)))
		{
			return LodeSchemaResolveResult.Blocked;
		}

		string path = reference;
		if (!Path.IsPathFullyQualified(path))
		{
			if (documentSource is null || !Path.IsPathFullyQualified(documentSource))
			{
				return LodeSchemaResolveResult.NotFound;
			}

			path = Path.Combine(Path.GetDirectoryName(documentSource) ?? documentSource, reference);
		}

		try
		{
			string written = Path.GetFullPath(path);
			string[] real = [.. _roots.Select(static root => Follow(root) ?? root)];
			if (!IsBelow(written, _roots) && !IsBelow(written, real))
			{
				return LodeSchemaResolveResult.Blocked;
			}

			if (Follow(written) is not { } target || !IsBelow(target, real))
			{
				return LodeSchemaResolveResult.Blocked;
			}

			FileInfo file = new(target);
			if (!file.Exists)
			{
				return LodeSchemaResolveResult.NotFound;
			}

			// A pipe or device has no length, and opening one can wait without end, so what has none is not opened.
			return file.Length == 0 ? LodeSchemaResolveResult.Loaded(ReadOnlyMemory<byte>.Empty, target) : Read(target, maxBytes, cancellationToken);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException or ArgumentException or NotSupportedException)
		{
			return LodeSchemaResolveResult.NotFound;
		}
	}

	private static bool IsBelow(string path, string[] folders)
		=> folders.Any(folder => path.Equals(folder, _comparison)
			|| path.StartsWith(Path.EndsInDirectorySeparator(folder) ? folder : folder + Path.DirectorySeparatorChar, _comparison));

	// The path without links, followed part by part as the system does; null for links without an end.
	private static string? Follow(string path)
	{
		string current = Path.GetPathRoot(path) ?? string.Empty;
		Stack<string> parts = new();
		Push(parts, path[current.Length..]);
		int links = 0;
		while (parts.TryPop(out string? part))
		{
			if (part == "..")
			{
				current = Path.GetDirectoryName(current) ?? current;
				continue;
			}

			string next = Path.Combine(current, part);
			if (new FileInfo(next).LinkTarget is not { } target)
			{
				current = next;
				continue;
			}

			if (++links > MAX_LINKS)
			{
				return null;
			}

			if (Path.IsPathRooted(target))
			{
				string root = Path.GetPathRoot(target) ?? string.Empty;
				current = Path.IsPathFullyQualified(target) ? root : Path.GetPathRoot(current) ?? string.Empty;
				target = target[root.Length..];
			}

			Push(parts, target);
		}

		return current;
	}

	private static void Push(Stack<string> parts, string path)
	{
		string[] split = path.Split(_separators, StringSplitOptions.RemoveEmptyEntries);
		for (int index = split.Length - 1; index >= 0; index--)
		{
			if (split[index] != ".")
			{
				parts.Push(split[index]);
			}
		}
	}

	private static LodeSchemaResolveResult Read(string path, int maxBytes, CancellationToken cancellationToken)
	{
		using FileStream file = new(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 1);
		if (file.CanSeek && file.Length > maxBytes)
		{
			return LodeSchemaResolveResult.TooLarge;
		}

		using MemoryStream content = new();
		byte[] chunk = new byte[(int)Math.Min(16384L, maxBytes + 1L)];
		int read;
		while ((read = file.Read(chunk, 0, (int)Math.Min(chunk.Length, maxBytes + 1L - content.Length))) > 0)
		{
			cancellationToken.ThrowIfCancellationRequested();
			content.Write(chunk, 0, read);
			if (content.Length > maxBytes)
			{
				return LodeSchemaResolveResult.TooLarge;
			}
		}

		return LodeSchemaResolveResult.Loaded(content.ToArray(), path);
	}
}
