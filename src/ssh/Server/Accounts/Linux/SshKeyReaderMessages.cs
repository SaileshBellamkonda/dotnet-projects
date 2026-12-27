// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;

using GoldBull.Ssh.Keys;
using GoldBull.Ssh.Models;

namespace GoldBull.Ssh.Server.Accounts.Linux;

/// <summary>What the server asks a key reader, and what it answers.</summary>
/// <remarks>
/// <para>
/// Each message is its length in four bytes and its fields as <see cref="BinaryWriter"/> writes them. The reader acts for
/// a user who is not trusted, so every length, count and key type of its answer is held to a maximum or a list.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
internal static class SshKeyReaderMessages
{
	private const int LARGEST_REQUEST = 1 << 20;
	private const int LARGEST_REPLY = 4 << 20;
	private const int MOST_KEYS = 4096;
	private const int LARGEST_BLOB = 16 * 1024;
	private const int MOST_OPTIONS = 64;

	/// <summary>The names of the key types a reader and the server take.</summary>
	public static readonly IReadOnlySet<string> KeyTypes =
		new SshKeyStoreOptions().KeyTypes.Select(static type => type.Name).ToHashSet(StringComparer.Ordinal);

	/// <summary>What to do with the keys.</summary>
	internal enum Operation
	{
		Find,
		Add,
		Remove,
	}

	/// <summary>Whose keys to read or change and where.</summary>
	/// <param name="Name">The name of the account, which entries of the library's file carry.</param>
	/// <param name="HomeDirectory">The home folder.</param>
	/// <param name="Act">What to do.</param>
	/// <param name="Key">The key to add, or the key to remove; <see langword="null"/> for a lookup.</param>
	internal sealed record Request(string Name, string HomeDirectory, Operation Act = Operation.Find, SshAuthorizedKey? Key = null);

	/// <summary>The keys, or why none of them is used.</summary>
	/// <param name="Keys">The keys; empty for a refusal.</param>
	/// <param name="Refusal">The reason, or <see langword="null"/>.</param>
	/// <param name="Failure">The kind of the refusal.</param>
	/// <param name="Removed">Whether a removal found the key.</param>
	internal sealed record Reply(IReadOnlyList<SshAuthorizedKey> Keys, string? Refusal, SshKeyFailure Failure, bool Removed = false);

	public static Task WriteAsync(Stream channel, Request request, CancellationToken cancellationToken) =>
		SendAsync(channel, LARGEST_REQUEST, writer =>
		{
			writer.Write(request.Name);
			writer.Write(request.HomeDirectory);
			writer.Write((byte)request.Act);
			writer.Write(request.Key is not null);

			if (request.Key is { } key)
			{
				Write(writer, key);
			}
		}, cancellationToken);

	/// <summary>Reads what the server asks.</summary>
	/// <param name="channel">The channel to the server.</param>
	/// <param name="types">The names of the key types that are taken.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>The request.</returns>
	public static async Task<Request> ReadRequestAsync(Stream channel, IReadOnlySet<string> types, CancellationToken cancellationToken) =>
		await ReceiveAsync(
			channel,
			LARGEST_REQUEST,
			reader => new Request(
				reader.ReadString(),
				reader.ReadString(),
				(Operation)reader.ReadByte(),
				reader.ReadBoolean() ? ReadKey(reader, types) : null),
			cancellationToken).ConfigureAwait(false);

	public static Task WriteAsync(Stream channel, Reply reply, CancellationToken cancellationToken) =>
		SendAsync(channel, LARGEST_REPLY, writer =>
		{
			writer.Write(reply.Refusal is not null);

			if (reply.Refusal is not null)
			{
				writer.Write((int)reply.Failure);
				writer.Write(reply.Refusal);

				return;
			}

			writer.Write(reply.Removed);
			writer.Write(reply.Keys.Count);

			foreach (SshAuthorizedKey key in reply.Keys)
			{
				Write(writer, key);
			}
		}, cancellationToken);

	/// <summary>Reads the answer of a reader.</summary>
	/// <param name="channel">The channel to the reader.</param>
	/// <param name="types">The names of the key types that are taken.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>The answer.</returns>
	/// <exception cref="IOException">Thrown when the answer is cut short or not as written.</exception>
	public static async Task<Reply> ReadReplyAsync(Stream channel, IReadOnlySet<string> types, CancellationToken cancellationToken) =>
		await ReceiveAsync(channel, LARGEST_REPLY, reader =>
		{
			if (reader.ReadBoolean())
			{
				SshKeyFailure failure = (SshKeyFailure)reader.ReadInt32();

				return new Reply([], reader.ReadString(), failure);
			}

			bool removed = reader.ReadBoolean();
			SshAuthorizedKey[] keys = new SshAuthorizedKey[Bounded(reader.ReadInt32(), MOST_KEYS)];

			for (int i = 0; i < keys.Length; i++)
			{
				keys[i] = ReadKey(reader, types);
			}

			return new Reply(keys, Refusal: null, SshKeyFailure.Unspecified, removed);
		}, cancellationToken).ConfigureAwait(false);

	private static void Write(BinaryWriter writer, SshAuthorizedKey key)
	{
		writer.Write(key.Key.Blob.Length);
		writer.Write(key.Key.Blob.Span);
		writer.Write(key.Owner is not null);

		if (key.Owner is not null)
		{
			writer.Write(key.Owner);
		}

		writer.Write(key.Expires is not null);

		if (key.Expires is DateTimeOffset expires)
		{
			writer.Write(expires.ToUnixTimeMilliseconds());
		}

		writer.Write(key.Options.Count);

		foreach (SshAuthorizedKeyOption option in key.Options)
		{
			writer.Write(option.Name);
			writer.Write(option.Value);
			writer.Write(option.IsCritical);
		}
	}

	private static SshAuthorizedKey ReadKey(BinaryReader reader, IReadOnlySet<string> types)
	{
		int length = Bounded(reader.ReadInt32(), LARGEST_BLOB);
		byte[] blob = reader.ReadBytes(length);

		if (blob.Length != length)
		{
			throw Malformed();
		}

		string? owner = reader.ReadBoolean() ? reader.ReadString() : null;
		DateTimeOffset? expires = reader.ReadBoolean() ? DateTimeOffset.FromUnixTimeMilliseconds(reader.ReadInt64()) : null;
		SshAuthorizedKeyOption[] options = new SshAuthorizedKeyOption[Bounded(reader.ReadInt32(), MOST_OPTIONS)];

		for (int option = 0; option < options.Length; option++)
		{
			options[option] = new SshAuthorizedKeyOption(reader.ReadString(), reader.ReadString(), reader.ReadBoolean());
		}

		return new SshAuthorizedKey { Key = PublicKey(blob, types), Owner = owner, Expires = expires, Options = options };
	}

	// RFC 4253 section 6.6: the blob starts with the name of the key type, as a length and that many characters.
	private static SshPublicKey PublicKey(byte[] blob, IReadOnlySet<string> types)
	{
		uint length = blob.Length < sizeof(uint) ? uint.MaxValue : BinaryPrimitives.ReadUInt32BigEndian(blob);
		string type = length <= blob.Length - sizeof(uint) ? System.Text.Encoding.ASCII.GetString(blob, sizeof(uint), (int)length) : "";

		return types.Contains(type) ? new SshPublicKey { KeyType = type, Blob = blob } : throw Malformed();
	}

	private static int Bounded(int value, int maximum) => value >= 0 && value <= maximum ? value : throw Malformed();

	private static IOException Malformed() => new("A message of the key reader is not as written.");

	private static async Task SendAsync(Stream channel, int maximum, Action<BinaryWriter> write, CancellationToken cancellationToken)
	{
		using MemoryStream message = new();

		using (BinaryWriter writer = new(message, System.Text.Encoding.UTF8, leaveOpen: true))
		{
			writer.Write(0);
			write(writer);
		}

		byte[] bytes = message.ToArray();

		if (bytes.Length - sizeof(int) > maximum)
		{
			throw new IOException("A message of the key reader is too large.");
		}

		BinaryPrimitives.WriteInt32LittleEndian(bytes, bytes.Length - sizeof(int));
		await channel.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
	}

	private static async Task<T> ReceiveAsync<T>(Stream channel, int maximum, Func<BinaryReader, T> read, CancellationToken cancellationToken)
	{
		byte[] length = new byte[sizeof(int)];
		await channel.ReadExactlyAsync(length, cancellationToken).ConfigureAwait(false);
		byte[] message = new byte[Bounded(BinaryPrimitives.ReadInt32LittleEndian(length), maximum)];
		await channel.ReadExactlyAsync(message, cancellationToken).ConfigureAwait(false);
		using BinaryReader reader = new(new MemoryStream(message), System.Text.Encoding.UTF8);

		try
		{
			return read(reader);
		}
		catch (Exception exception) when (exception is FormatException or ArgumentOutOfRangeException)
		{
			throw new IOException("A message of the key reader is not as written.", exception);
		}
	}
}
