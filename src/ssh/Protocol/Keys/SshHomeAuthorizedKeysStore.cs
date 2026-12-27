// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>
/// The login keys in a user's home folder: the file of this library and the text <c>authorized_keys</c> file.
/// </summary>
/// <remarks>
/// <para>
/// A lookup returns the keys of both files. For a key that is in both, the entry of the library's file alone counts, with
/// its restrictions and expiry. A file that is there and cannot be used fails the lookup, so that no key of either file
/// is used. Keys are added to the library's file only; a removal takes a key out of both. The formats are described in
/// <c>docs/dev/ssh/key-formats.md</c>.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class SshHomeAuthorizedKeysStore : ISshAuthorizedKeyStore
{
	/// <summary>The path of the library's file below a home folder.</summary>
	public const string KEYS_FILE = ".goldbull-ssh/authorized_keys.json";

	/// <summary>The path of the text file below a home folder.</summary>
	public const string TEXT_FILE = ".ssh/authorized_keys";

	/// <summary>
	/// The most bytes either file has. A user writes these files and every login attempt reads them, so the limit is
	/// below that of a store an administrator keeps; <see cref="SshKeyStoreOptions.MaximumFileSize"/> can lower it.
	/// </summary>
	public const int MAXIMUM_FILE_SIZE = 1024 * 1024;

	private readonly Func<string, string?> _homeDirectory;
	private readonly ISshKeyFileAccess _files;
	private readonly IReadOnlyList<ISshKeyType> _types;
	private readonly SshKeyStoreOptions _options;
	private readonly int _maximum;
	private readonly TimeProvider _time;

	/// <summary>Initializes a new instance of the <see cref="SshHomeAuthorizedKeysStore"/> class.</summary>
	/// <param name="homeDirectory">
	/// Gives the home folder of a user, or <see langword="null"/> for a user without one. The name comes from the peer and
	/// is untrusted.
	/// </param>
	/// <param name="options">What the files are read with; <see langword="null"/> for the defaults.</param>
	/// <param name="files">How the files are reached; <see langword="null"/> for <see cref="SshKeyFileAccess"/>.</param>
	/// <exception cref="ArgumentException">Thrown when an option is not usable.</exception>
	public SshHomeAuthorizedKeysStore(Func<string, string?> homeDirectory, SshKeyStoreOptions? options = null, ISshKeyFileAccess? files = null)
	{
		ArgumentNullException.ThrowIfNull(homeDirectory);
		options ??= new SshKeyStoreOptions();
		ArgumentNullException.ThrowIfNull(options.KeyTypes, nameof(options));
		ArgumentNullException.ThrowIfNull(options.TimeProvider, nameof(options));
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaximumFileSize, nameof(options));
		_homeDirectory = homeDirectory;
		_types = [.. options.KeyTypes];
		_maximum = Math.Min(options.MaximumFileSize, MAXIMUM_FILE_SIZE);
		_time = options.TimeProvider;
		_options = new SshKeyStoreOptions
		{
			KeyTypes = _types,
			MaximumFileSize = _maximum,
			TimeProvider = _time,
			CheckPermissions = options.CheckPermissions,
		};
		_files = files ?? new SshKeyFileAccess(_options);
	}

	/// <inheritdoc />
	/// <exception cref="SshKeyException">Thrown when a file is refused, is too large or does not follow its format.</exception>
	public async ValueTask<IReadOnlyList<SshAuthorizedKey>> FindAsync(string userName, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(userName);

		if (Paths(userName) is not (string keysPath, string textPath))
		{
			return [];
		}

		// The library's file first: a removal writes the text file first, so no key is seen without the entry that
		// restricts it.
		SshStoreFile<SshAuthorizedKeysFile.Stored> keys = SshAuthorizedKeysFile.Open(keysPath, _types, _options);
		List<SshAuthorizedKey> own = [.. (await ReadKeysAsync(keys, keysPath, cancellationToken).ConfigureAwait(false) ?? [])
			.Where(stored => stored.Entry.User == userName)
			.Select(static stored => stored.Entry.Key)];
		ReadOnlyMemory<byte> text = await ReadAsync(textPath, cancellationToken).ConfigureAwait(false) ?? default;
		DateTimeOffset now = _time.GetUtcNow();
		List<SshAuthorizedKey> found = [.. own.Where(key => SshAuthorizedKeysFile.IsInForce(key, now))];

		HashSet<string> overridden = new(own.Select(static key => Convert.ToBase64String(key.Key.Blob.Span)), StringComparer.Ordinal);

		foreach (Range range in Lines(text))
		{
			if (SshTextAuthorizedKeys.ParseLine(text.Span[range], out _, _options) is SshAuthorizedKey key
				&& (key.Expires is not DateTimeOffset expires || expires > now)
				&& !overridden.Contains(Convert.ToBase64String(key.Key.Blob.Span)))
			{
				found.Add(key);
			}
		}

		return found;
	}

	/// <inheritdoc />
	/// <remarks>
	/// Only the library's file is written. An entry of the same key is replaced. A key that is held back is not added: one
	/// whose entries there have all expired or cannot be applied, or one with no entry there that the text file names in
	/// expired or rejected lines only.
	/// </remarks>
	/// <exception cref="ArgumentException">
	/// Thrown when the user has no home folder, an option is not complete or is critical and unknown, or the entry is too
	/// long.
	/// </exception>
	/// <exception cref="SshKeyException">
	/// Thrown when a file is refused or cannot be written, or a file holds the key back.
	/// </exception>
	public async ValueTask AddAsync(string userName, SshAuthorizedKey key, CancellationToken cancellationToken = default)
	{
		ReadOnlyMemory<byte> line = SshAuthorizedKeysFile.Write(userName, key, _types);

		if (Paths(userName) is not (string keysPath, string textPath))
		{
			throw new ArgumentException("The user has no home folder.", nameof(userName));
		}

		SshStoreFile<SshAuthorizedKeysFile.Stored> file = SshAuthorizedKeysFile.Open(keysPath, _types, _options);
		IAsyncDisposable gate = await _files.LockAsync(keysPath, cancellationToken).ConfigureAwait(false);

		await using (gate.ConfigureAwait(false))
		{
			List<(ReadOnlyMemory<byte> Line, SshAuthorizedKeysFile.Stored Entry)> entries =
				await ReadKeysAsync(file, keysPath, cancellationToken).ConfigureAwait(false) ?? [];

			(ReadOnlyMemory<byte> Line, SshAuthorizedKeysFile.Stored Entry)[] same =
				[.. entries.Where(stored => Holds(stored.Entry, userName, key.Key.Blob))];

			if (same.Length == 0)
			{
				await DemandNotHeldBackAsync(textPath, key.Key.Blob.ToArray(), cancellationToken).ConfigureAwait(false);
			}
			else if (!Array.Exists(same, stored => SshAuthorizedKeysFile.IsInForce(stored.Entry.Key, _time.GetUtcNow())))
			{
				throw new SshKeyException($"'{keysPath}' holds the key back, in an entry that has expired or cannot be applied.");
			}

			_ = entries.RemoveAll(stored => Holds(stored.Entry, userName, key.Key.Blob));

			entries.Add((line, new SshAuthorizedKeysFile.Stored(userName, key)));
			await _files.ReplaceAsync(keysPath, file.Content(entries), cancellationToken).ConfigureAwait(false);
		}
	}

	/// <inheritdoc />
	/// <remarks>
	/// Every line of the text file that holds the key goes, whatever its options are; every other byte stays. The text
	/// file is written first: where the second write fails, the key still has the restrictions of the library's entry.
	/// </remarks>
	/// <exception cref="SshKeyException">Thrown when a file is refused or cannot be written.</exception>
	public async ValueTask<bool> RemoveAsync(string userName, SshPublicKey publicKey, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(userName);
		ArgumentNullException.ThrowIfNull(publicKey);

		if (Paths(userName) is not (string keysPath, string textPath))
		{
			return false;
		}

		// Nothing is locked, and so no folder made, for a file that is not there.
		bool hasKeys = await ReadAsync(keysPath, cancellationToken).ConfigureAwait(false) is not null;
		bool hasText = await ReadAsync(textPath, cancellationToken).ConfigureAwait(false) is not null;
		// A file that appears from here on is not read: what is not locked is not written.
		IAsyncDisposable? keysGate = hasKeys ? await _files.LockAsync(keysPath, cancellationToken).ConfigureAwait(false) : null;

		try
		{
			IAsyncDisposable? textGate = hasText ? await _files.LockAsync(textPath, cancellationToken).ConfigureAwait(false) : null;

			try
			{
				return await RemoveLockedAsync(
					userName, publicKey.Blob.ToArray(), hasKeys ? keysPath : null, hasText ? textPath : null, cancellationToken).ConfigureAwait(false);
			}
			finally
			{
				if (textGate is not null)
				{
					await textGate.DisposeAsync().ConfigureAwait(false);
				}
			}
		}
		finally
		{
			if (keysGate is not null)
			{
				await keysGate.DisposeAsync().ConfigureAwait(false);
			}
		}
	}

	// Lines that name the key, none of which gives it, hold it back: it is rejected or has expired there.
	private async ValueTask DemandNotHeldBackAsync(string textPath, byte[] blob, CancellationToken cancellationToken)
	{
		ReadOnlyMemory<byte> text = await ReadAsync(textPath, cancellationToken).ConfigureAwait(false) ?? default;
		DateTimeOffset now = _time.GetUtcNow();
		bool named = false;

		foreach (Range range in Lines(text))
		{
			ReadOnlySpan<byte> line = text.Span[range];
			line = line is [.., (byte)'\n'] ? line[..^1] : line;

			if (line.TrimStart((byte)' ').StartsWith((byte)'#') || !SshTextAuthorizedKeys.HoldsKey(line, blob))
			{
				continue;
			}

			if (SshTextAuthorizedKeys.ParseLine(line, out _, _options) is SshAuthorizedKey held
				&& (held.Expires is not DateTimeOffset expires || expires > now))
			{
				return;
			}

			named = true;
		}

		if (named)
		{
			throw new SshKeyException($"'{textPath}' holds the key back, in a line that is rejected or has expired.");
		}
	}

	private static bool Holds(SshAuthorizedKeysFile.Stored stored, string userName, ReadOnlyMemory<byte> blob) =>
		stored.User == userName && stored.Key.Key.Blob.Span.SequenceEqual(blob.Span);

	private async ValueTask<bool> RemoveLockedAsync(
		string userName,
		byte[] blob,
		string? keysPath,
		string? textPath,
		CancellationToken cancellationToken)
	{
		// Both files are read before either is written, so that one that cannot be used leaves both as they are.
		SshStoreFile<SshAuthorizedKeysFile.Stored>? file = keysPath is null ? null : SshAuthorizedKeysFile.Open(keysPath, _types, _options);
		List<(ReadOnlyMemory<byte> Line, SshAuthorizedKeysFile.Stored Entry)> entries =
			file is null ? [] : await ReadKeysAsync(file, keysPath!, cancellationToken).ConfigureAwait(false) ?? [];
		ReadOnlyMemory<byte> text = textPath is null ? default : await ReadAsync(textPath, cancellationToken).ConfigureAwait(false) ?? default;
		ArrayBufferWriter<byte> rest = new();

		foreach (Range range in Lines(text))
		{
			ReadOnlySpan<byte> line = text.Span[range];

			if (!SshTextAuthorizedKeys.HoldsKey(line is [.., (byte)'\n'] ? line[..^1] : line, blob))
			{
				rest.Write(line);
			}
		}

		bool inText = rest.WrittenCount < text.Length;

		if (inText)
		{
			await _files.ReplaceAsync(textPath!, rest.WrittenMemory, cancellationToken).ConfigureAwait(false);
		}

		bool inKeys = entries.RemoveAll(stored => Holds(stored.Entry, userName, blob)) > 0;

		if (inKeys)
		{
			await _files.ReplaceAsync(keysPath!, file!.Content(entries), cancellationToken).ConfigureAwait(false);
		}

		return inText || inKeys;
	}

	// The lines of a text, each with its line end, so that they join to the whole again.
	private static IEnumerable<Range> Lines(ReadOnlyMemory<byte> text)
	{
		for (int start = 0; start < text.Length;)
		{
			int end = text.Span[start..].IndexOf((byte)'\n');
			int next = end < 0 ? text.Length : start + end + 1;

			yield return start..next;

			start = next;
		}
	}

	private (string Keys, string Text)? Paths(string userName) =>
		_homeDirectory(userName) is string { Length: > 0 } home
			? (Path.GetFullPath(Path.Combine(home, KEYS_FILE)), Path.GetFullPath(Path.Combine(home, TEXT_FILE)))
			: null;

	private async ValueTask<List<(ReadOnlyMemory<byte> Line, SshAuthorizedKeysFile.Stored Entry)>?> ReadKeysAsync(
		SshStoreFile<SshAuthorizedKeysFile.Stored> file,
		string path,
		CancellationToken cancellationToken) =>
		await ReadAsync(path, cancellationToken).ConfigureAwait(false) is ReadOnlyMemory<byte> content ? file.Parse(content) : null;

	// Null for a file that is not there.
	private async ValueTask<ReadOnlyMemory<byte>?> ReadAsync(string path, CancellationToken cancellationToken)
	{
		Stream? stream = await _files.OpenReadAsync(path, cancellationToken).ConfigureAwait(false);

		if (stream is null)
		{
			return null;
		}

		ArrayBufferWriter<byte>? content;

		try
		{
			await using (stream.ConfigureAwait(false))
			{
				content = await SshOwnerOnlyFile.ReadBoundedAsync(stream, _maximum, cancellationToken).ConfigureAwait(false);
			}
		}
		catch (IOException exception)
		{
			throw new SshKeyException($"'{path}' cannot be read.", exception);
		}

		return content?.WrittenMemory ?? throw new SshKeyException($"'{path}' is larger than {_maximum.ToString(CultureInfo.InvariantCulture)} bytes.")
		{
			Failure = SshKeyFailure.LimitExceeded,
		};
	}
}
