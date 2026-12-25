// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text.Json;

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>The known hosts store in a file of our own format.</summary>
/// <remarks>
/// <para>
/// The format is described in <c>docs/dev/ssh/key-formats.md</c>. The file is read on every call, so changes by other
/// processes are seen. A file that cannot be read completely fails the call and is not rewritten.
/// </para>
/// <para>
/// A change replaces the file. The new file is flushed to disk, its folder is not, so a crash just after a change can
/// lose it, a removal or a revocation included. The file then holds the old content, complete.
/// </para>
/// <para>
/// Specification: RFC 4251 section 4.1.
/// </para>
/// </remarks>
public sealed class SshKnownHostsFile : ISshKnownHostStore
{
	private const string FORMAT = "goldbull.known-hosts";
	private const string TRUSTED = "trusted";
	private const string CERTIFICATE_AUTHORITY = "certificate-authority";
	private const string REVOKED = "revoked";

	private readonly SshStoreFile<SshKnownHost> _file;

	private readonly IReadOnlyList<ISshKeyType> _types;

	/// <summary>Initializes a new instance of the <see cref="SshKnownHostsFile"/> class.</summary>
	/// <param name="path">The path of the file, which is created on the first change.</param>
	/// <param name="options">What the file is read with; <see langword="null"/> for the defaults.</param>
	/// <exception cref="ArgumentException">
	/// Thrown when <paramref name="path"/> is empty or an option is not usable.
	/// </exception>
	public SshKnownHostsFile(string path, SshKeyStoreOptions? options = null)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);
		options ??= new SshKeyStoreOptions();
		ArgumentNullException.ThrowIfNull(options.KeyTypes, nameof(options));
		_types = [.. options.KeyTypes];
		_file = new SshStoreFile<SshKnownHost>(path, FORMAT, (element, line) => Read(element, path, line, _types), options);
	}

	/// <inheritdoc />
	/// <exception cref="SshKeyException">
	/// Thrown when the file cannot be read, can be written by others, is too large or does not follow its format.
	/// </exception>
	public async ValueTask<IReadOnlyList<SshKnownHost>> FindAsync(string hostName, int port, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(hostName);
		List<(ReadOnlyMemory<byte> Line, SshKnownHost Entry)> entries = await _file.ReadAsync(cancellationToken).ConfigureAwait(false);

		return [.. entries.Select(static stored => stored.Entry).Where(entry => entry.Port == port && SameName(entry.HostName, hostName))];
	}

	/// <inheritdoc />
	/// <exception cref="ArgumentException">Thrown when the entry is not one the format can hold.</exception>
	/// <exception cref="SshKeyException">Thrown when the file does not follow its format.</exception>
	public async ValueTask AddAsync(SshKnownHost entry, CancellationToken cancellationToken = default)
	{
		ReadOnlyMemory<byte> line = Write(entry);

		await _file.UpdateAsync(
			entries =>
			{
				entries.Add((line, entry));

				return true;
			},
			cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	/// <exception cref="SshKeyException">Thrown when the file does not follow its format.</exception>
	public async ValueTask<bool> RemoveAsync(SshKnownHost entry, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(entry);

		return await _file.UpdateAsync(entries => entries.RemoveAll(stored => Same(stored.Entry, entry)) > 0, cancellationToken)
			.ConfigureAwait(false);
	}

	/// <inheritdoc />
	/// <exception cref="ArgumentException">Thrown when the replacement is not an entry the format can hold.</exception>
	/// <exception cref="SshKeyException">Thrown when the file does not follow its format.</exception>
	public async ValueTask<bool> ReplaceAsync(SshKnownHost current, SshKnownHost replacement, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(current);
		ReadOnlyMemory<byte> line = Write(replacement);

		return await _file.UpdateAsync(
			entries =>
			{
				int first = entries.FindIndex(stored => Same(stored.Entry, current));

				if (first < 0)
				{
					return false;
				}

				entries.RemoveAll(stored => Same(stored.Entry, current));
				entries.Insert(first, (line, replacement));

				return true;
			},
			cancellationToken).ConfigureAwait(false);
	}

	private static bool SameName(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

	private static bool Same(SshKnownHost left, SshKnownHost right) =>
		left.Port == right.Port && left.Kind == right.Kind && SameName(left.HostName, right.HostName) && left.Key.Blob.Span.SequenceEqual(right.Key.Blob.Span);

	private static SshKnownHost Read(JsonElement element, string path, int line, IReadOnlyList<ISshKeyType> types)
	{
		Dictionary<string, JsonElement> members = SshStoreMembers.Read(element, "kind", "host", "port", "key");
		SshKnownHostKind kind = SshStoreMembers.Text(members, "kind") switch
		{
			TRUSTED => SshKnownHostKind.Trusted,
			CERTIFICATE_AUTHORITY => SshKnownHostKind.CertificateAuthority,
			REVOKED => SshKnownHostKind.Revoked,
			_ => throw new FormatException("names a kind the format does not have"),
		};
		string host = SshStoreMembers.Text(members, "host");
		int port = SshStoreMembers.Required(members, "port").GetInt32();

		return host.Length > 0 && port is > 0 and <= ushort.MaxValue
			? new SshKnownHost
			{
				HostName = host,
				Port = port,
				Kind = kind,
				Key = SshStoreMembers.Key(members, types),
				Source = $"{path}:{line.ToString(CultureInfo.InvariantCulture)}",
			}
			: throw new FormatException("has a host or a port outside its range");
	}

	private ReadOnlyMemory<byte> Write(SshKnownHost entry)
	{
		ArgumentNullException.ThrowIfNull(entry);
		ArgumentException.ThrowIfNullOrEmpty(entry.HostName, nameof(entry));
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(entry.Port, nameof(entry));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(entry.Port, ushort.MaxValue, nameof(entry));
		string kind = entry.Kind switch
		{
			SshKnownHostKind.Trusted => TRUSTED,
			SshKnownHostKind.CertificateAuthority => CERTIFICATE_AUTHORITY,
			SshKnownHostKind.Revoked => REVOKED,
			_ => throw new ArgumentOutOfRangeException(nameof(entry), "The kind of the entry is not known."),
		};

		// What is written has to read back as the same key type, or the file would not be read again.
		if (SshKeyEncoding.ReadPublicKey(entry.Key.Blob)?.KeyType != entry.Key.KeyType)
		{
			throw new ArgumentException("The key blob does not start with the name of its key type.", nameof(entry));
		}

		if (!SshStoreMembers.IsValid(entry.Key, _types))
		{
			throw new ArgumentException("The key is damaged or not acceptable for its key type.", nameof(entry));
		}

		return SshStoreFile<SshKnownHost>.Line(writer =>
		{
			writer.WriteString("kind", kind);
			writer.WriteString("host", entry.HostName);
			writer.WriteNumber("port", entry.Port);
			writer.WriteBase64String("key", entry.Key.Blob.Span);
		});
	}
}
