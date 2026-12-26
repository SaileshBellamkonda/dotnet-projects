// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json;

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>The authorized keys store in a file of our own format.</summary>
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
/// A key with a critical option that is not an attribute of the public key subsystem is not returned, because nothing
/// is known to enforce it.
/// </para>
/// <para>
/// Specification: RFC 4819 section 4.1.
/// </para>
/// </remarks>
public sealed class SshAuthorizedKeysFile : ISshAuthorizedKeyStore
{
	private const string FORMAT = "goldbull.authorized-keys";
	private const string TIME = "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'";

	// The attributes of RFC 4819 section 4.1.
	private static readonly FrozenSet<string> _attributes = FrozenSet.ToFrozenSet(
		["comment", "comment-language", "command-override", "subsystem", "x11", "shell", "exec", "agent", "env", "from", "port-forward", "reverse-forward"],
		StringComparer.Ordinal);

	private readonly SshStoreFile<Stored> _file;

	private readonly IReadOnlyList<ISshKeyType> _types;

	private readonly TimeProvider _time;

	/// <summary>Initializes a new instance of the <see cref="SshAuthorizedKeysFile"/> class.</summary>
	/// <param name="path">The path of the file, which is created on the first change.</param>
	/// <param name="options">What the file is read with; <see langword="null"/> for the defaults.</param>
	/// <exception cref="ArgumentException">
	/// Thrown when <paramref name="path"/> is empty or an option is not usable.
	/// </exception>
	public SshAuthorizedKeysFile(string path, SshKeyStoreOptions? options = null)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);
		options ??= new SshKeyStoreOptions();
		ArgumentNullException.ThrowIfNull(options.KeyTypes, nameof(options));
		ArgumentNullException.ThrowIfNull(options.TimeProvider, nameof(options));
		_types = [.. options.KeyTypes];
		_time = options.TimeProvider;
		_file = Open(path, _types, options);
	}

	/// <inheritdoc />
	/// <exception cref="SshKeyException">
	/// Thrown when the file cannot be read, can be written by others, is too large or does not follow its format.
	/// </exception>
	public async ValueTask<IReadOnlyList<SshAuthorizedKey>> FindAsync(string userName, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(userName);
		List<(ReadOnlyMemory<byte> Line, Stored Entry)> entries = await _file.ReadAsync(cancellationToken).ConfigureAwait(false);
		DateTimeOffset now = _time.GetUtcNow();

		// An expired key no longer authenticates; it stays in the file until it is removed.
		return
		[
			.. entries
				.Where(stored => stored.Entry.User == userName && IsInForce(stored.Entry.Key, now))
				.Select(static stored => stored.Entry.Key),
		];
	}

	/// <inheritdoc />
	/// <exception cref="ArgumentException">
	/// Thrown when the user name is empty, an option is not complete or is critical and unknown, or the entry is too long.
	/// </exception>
	/// <exception cref="SshKeyException">Thrown when the file does not follow its format.</exception>
	public async ValueTask AddAsync(string userName, SshAuthorizedKey key, CancellationToken cancellationToken = default)
	{
		ReadOnlyMemory<byte> line = Write(userName, key, _types);

		await _file.UpdateAsync(
			entries =>
			{
				entries.Add((line, new Stored(userName, key)));

				return true;
			},
			cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	/// <exception cref="SshKeyException">Thrown when the file does not follow its format.</exception>
	public async ValueTask<bool> RemoveAsync(string userName, SshPublicKey publicKey, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(userName);
		ArgumentNullException.ThrowIfNull(publicKey);

		return await _file.UpdateAsync(
			entries => entries.RemoveAll(stored => stored.Entry.User == userName && stored.Entry.Key.Key.Blob.Span.SequenceEqual(publicKey.Blob.Span)) > 0,
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Gets a file of this format, for a store that reads and writes it itself.</summary>
	internal static SshStoreFile<Stored> Open(string path, IReadOnlyList<ISshKeyType> types, SshKeyStoreOptions options) =>
		new(path, FORMAT, (element, _) => Read(element, types), options);

	/// <summary>Says whether a lookup may return an entry: all its restrictions are enforced and it has not expired.</summary>
	internal static bool IsInForce(SshAuthorizedKey key, DateTimeOffset now) =>
		key.Options.All(Enforceable) && (key.Expires is not DateTimeOffset expires || expires > now);

	private static bool Enforceable(SshAuthorizedKeyOption option) => !option.IsCritical || _attributes.Contains(option.Name);

	private static Stored Read(JsonElement element, IReadOnlyList<ISshKeyType> types)
	{
		Dictionary<string, JsonElement> members = SshStoreMembers.Read(element, "user", "key", "owner", "expires", "options");
		string user = SshStoreMembers.Text(members, "user");
		DateTimeOffset? expires = null;

		if (members.ContainsKey("expires"))
		{
			expires = DateTimeOffset.ParseExact(
				SshStoreMembers.Text(members, "expires"),
				TIME,
				CultureInfo.InvariantCulture,
				DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
		}

		return user.Length == 0
			? throw new FormatException("has an empty user name")
			: new Stored(user, new SshAuthorizedKey
			{
				Key = SshStoreMembers.Key(members, types),
				Owner = members.ContainsKey("owner") ? SshStoreMembers.Text(members, "owner") : null,
				Expires = expires,
				Options = members.TryGetValue("options", out JsonElement options) ? [.. options.EnumerateArray().Select(Option)] : [],
			});
	}

	private static SshAuthorizedKeyOption Option(JsonElement element)
	{
		Dictionary<string, JsonElement> members = SshStoreMembers.Read(element, "name", "value", "critical");
		string name = SshStoreMembers.Text(members, "name");

		return name.Length == 0
			? throw new FormatException("has an option without a name")
			: new SshAuthorizedKeyOption(name, SshStoreMembers.Text(members, "value"), SshStoreMembers.Required(members, "critical").GetBoolean());
	}

	/// <summary>Makes the line of an entry.</summary>
	/// <exception cref="ArgumentException">Thrown when the entry is not one this format takes.</exception>
	internal static ReadOnlyMemory<byte> Write(string userName, SshAuthorizedKey key, IReadOnlyList<ISshKeyType> types)
	{
		ArgumentException.ThrowIfNullOrEmpty(userName);
		ArgumentNullException.ThrowIfNull(key);

		if (SshKeyEncoding.ReadPublicKey(key.Key.Blob)?.KeyType != key.Key.KeyType)
		{
			throw new ArgumentException("The key blob does not start with the name of its key type.", nameof(key));
		}

		if (!SshStoreMembers.IsValid(key.Key, types))
		{
			throw new ArgumentException("The key is damaged or not acceptable for its key type.", nameof(key));
		}

		if (key.Options.Any(static option => string.IsNullOrEmpty(option.Name) || option.Value is null || !Enforceable(option)))
		{
			throw new ArgumentException("An option has no name or no value, or is critical and not an attribute of RFC 4819.", nameof(key));
		}

		return SshStoreFile<Stored>.Line(writer =>
		{
			writer.WriteString("user", userName);
			writer.WriteBase64String("key", key.Key.Blob.Span);

			if (key.Owner is not null)
			{
				writer.WriteString("owner", key.Owner);
			}

			if (key.Expires is DateTimeOffset expires)
			{
				writer.WriteString("expires", expires.UtcDateTime.ToString(TIME, CultureInfo.InvariantCulture));
			}

			if (key.Options.Count > 0)
			{
				writer.WriteStartArray("options");

				foreach (SshAuthorizedKeyOption option in key.Options)
				{
					writer.WriteStartObject();
					writer.WriteString("name", option.Name);
					writer.WriteString("value", option.Value);
					writer.WriteBoolean("critical", option.IsCritical);
					writer.WriteEndObject();
				}

				writer.WriteEndArray();
			}
		});
	}

	/// <summary>One line of the file.</summary>
	internal sealed record Stored(string User, SshAuthorizedKey Key);
}
