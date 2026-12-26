// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace GoldBull.Ssh.Server.Accounts.Linux;

/// <summary>What the server and a PAM helper process tell each other.</summary>
/// <remarks>
/// <para>
/// A request is its length in four bytes, one byte for what is asked, then the service, the user name, the user id and
/// the client's address, each as a length and UTF-8, and then the password, empty when none is asked about. An answer is
/// the outcome and the PAM result, four bytes each. Buffers that hold a password are pinned and cleared.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
internal static class SshPamMessages
{
	/// <summary>More than the largest request a client can make the server send.</summary>
	public const int LARGEST = 1 << 18;

	private const int FIELDS = 5;

	/// <summary>What the helper is asked to do.</summary>
	internal enum Kind : byte
	{
		/// <summary>Check a password.</summary>
		Authenticate = 1,

		/// <summary>Check the account and open its session.</summary>
		Admit = 2,

		/// <summary>
		/// Start the process of the admitted account. After the answer and its variables, the channel carries only what the
		/// server and that process tell each other.
		/// </summary>
		Run = 3,
	}

	/// <summary>What the helper found.</summary>
	internal enum Outcome
	{
		/// <summary>The password is right, or the account is admitted.</summary>
		Allowed = 0,

		/// <summary>A PAM function refused.</summary>
		Refused = 1,

		/// <summary>The name PAM ends with is not the account that was resolved.</summary>
		OtherUser = 2,

		/// <summary>There is no service file, so the library would take another service.</summary>
		NoService = 3,

		/// <summary>The password is right, and the account may not log in.</summary>
		AccountRefused = 4,
	}

	internal readonly record struct Request(Kind Kind, string Service, string UserName, string UserId, string RemoteHost, Memory<byte> Password);

	internal readonly record struct Reply(Outcome Outcome, int Code);

	public static async Task WriteRequestAsync(
		Stream channel,
		Kind kind,
		string service,
		string userName,
		string userId,
		string remoteHost,
		ReadOnlyMemory<char> password,
		CancellationToken cancellationToken)
	{
		int length = 1 + (FIELDS * sizeof(int))
			+ Encoding.UTF8.GetByteCount(service)
			+ Encoding.UTF8.GetByteCount(userName)
			+ Encoding.UTF8.GetByteCount(userId)
			+ Encoding.UTF8.GetByteCount(remoteHost)
			+ Encoding.UTF8.GetByteCount(password.Span);

		if (length > LARGEST)
		{
			throw new IOException("The request to the PAM helper is too large.");
		}

		byte[] message = GC.AllocateArray<byte>(sizeof(int) + length, pinned: true);

		try
		{
			BinaryPrimitives.WriteInt32LittleEndian(message, length);
			message[sizeof(int)] = (byte)kind;
			int at = sizeof(int) + 1;
			at = Write(message, at, service);
			at = Write(message, at, userName);
			at = Write(message, at, userId);
			at = Write(message, at, remoteHost);
			_ = Write(message, at, password.Span);

			await channel.WriteAsync(message, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(message);
		}
	}

	/// <summary>Reads a request, on the calling thread.</summary>
	/// <param name="channel">The channel to the server.</param>
	/// <param name="buffer">What holds the password of the request; the caller clears it.</param>
	/// <returns>The request, or <see langword="null"/> when the server closed the channel.</returns>
	/// <exception cref="IOException">Thrown when the request is cut short or not as written.</exception>
	public static Request? ReadRequest(Stream channel, out byte[] buffer)
	{
		buffer = [];
		Span<byte> head = stackalloc byte[sizeof(int)];

		if (channel.ReadAtLeast(head, sizeof(int), throwOnEndOfStream: false) is int read && read < sizeof(int))
		{
			return read == 0 ? null : throw Malformed();
		}

		int length = BinaryPrimitives.ReadInt32LittleEndian(head);

		if (length is < 1 + (FIELDS * sizeof(int)) or > LARGEST)
		{
			throw Malformed();
		}

		buffer = GC.AllocateArray<byte>(length, pinned: true);
		channel.ReadExactly(buffer);
		int at = 1;
		string service = Encoding.UTF8.GetString(Field(buffer, ref at).Span);
		string userName = Encoding.UTF8.GetString(Field(buffer, ref at).Span);
		string userId = Encoding.UTF8.GetString(Field(buffer, ref at).Span);
		string remoteHost = Encoding.UTF8.GetString(Field(buffer, ref at).Span);
		Memory<byte> password = Field(buffer, ref at);

		return at == length && (Kind)buffer[0] is Kind.Authenticate or Kind.Admit or Kind.Run
			? new Request((Kind)buffer[0], service, userName, userId, remoteHost, password)
			: throw Malformed();
	}

	public static void WriteReply(Stream channel, Reply reply)
	{
		Span<byte> message = stackalloc byte[2 * sizeof(int)];
		BinaryPrimitives.WriteInt32LittleEndian(message, (int)reply.Outcome);
		BinaryPrimitives.WriteInt32LittleEndian(message[sizeof(int)..], reply.Code);
		channel.Write(message);
	}

	public static async Task<Reply> ReadReplyAsync(Stream channel, CancellationToken cancellationToken)
	{
		byte[] message = new byte[2 * sizeof(int)];
		await channel.ReadExactlyAsync(message, cancellationToken).ConfigureAwait(false);
		int outcome = BinaryPrimitives.ReadInt32LittleEndian(message);

		return outcome is >= (int)Outcome.Allowed and <= (int)Outcome.AccountRefused
			? new Reply((Outcome)outcome, BinaryPrimitives.ReadInt32LittleEndian(message.AsSpan(sizeof(int))))
			: throw Malformed();
	}

	/// <summary>Writes the variables of the session: their length, then each name and value.</summary>
	public static void WriteVariables(Stream channel, IReadOnlyDictionary<string, string> variables)
	{
		int length = sizeof(int) + variables.Sum(static one =>
			(2 * sizeof(int)) + Encoding.UTF8.GetByteCount(one.Key) + Encoding.UTF8.GetByteCount(one.Value));

		// More than a session has any use for is left out whole.
		if (length > LARGEST)
		{
			variables = new Dictionary<string, string>(StringComparer.Ordinal);
			length = sizeof(int);
		}

		byte[] message = new byte[sizeof(int) + length];
		BinaryPrimitives.WriteInt32LittleEndian(message, length);
		BinaryPrimitives.WriteInt32LittleEndian(message.AsSpan(sizeof(int)), variables.Count);
		int at = 2 * sizeof(int);

		foreach ((string name, string value) in variables)
		{
			at = Write(message, at, name);
			at = Write(message, at, value);
		}

		channel.Write(message);
	}

	public static async Task<IReadOnlyDictionary<string, string>> ReadVariablesAsync(Stream channel, CancellationToken cancellationToken)
	{
		byte[] head = new byte[sizeof(int)];
		await channel.ReadExactlyAsync(head, cancellationToken).ConfigureAwait(false);
		int length = BinaryPrimitives.ReadInt32LittleEndian(head);

		if (length is < sizeof(int) or > LARGEST)
		{
			throw Malformed();
		}

		byte[] message = new byte[length];
		await channel.ReadExactlyAsync(message, cancellationToken).ConfigureAwait(false);
		int count = BinaryPrimitives.ReadInt32LittleEndian(message);

		if (count < 0 || count > (length - sizeof(int)) / (2 * sizeof(int)))
		{
			throw Malformed();
		}

		Dictionary<string, string> variables = new(StringComparer.Ordinal);
		int at = sizeof(int);

		for (int i = 0; i < count; i++)
		{
			string name = Encoding.UTF8.GetString(Field(message, ref at).Span);
			variables[name] = Encoding.UTF8.GetString(Field(message, ref at).Span);
		}

		return variables;
	}

	private static int Write(byte[] message, int at, ReadOnlySpan<char> value)
	{
		int length = Encoding.UTF8.GetBytes(value, message.AsSpan(at + sizeof(int)));
		BinaryPrimitives.WriteInt32LittleEndian(message.AsSpan(at), length);

		return at + sizeof(int) + length;
	}

	private static Memory<byte> Field(byte[] message, ref int at)
	{
		if (message.Length - at < sizeof(int))
		{
			throw Malformed();
		}

		int length = BinaryPrimitives.ReadInt32LittleEndian(message.AsSpan(at));
		at += sizeof(int);

		if (length < 0 || length > message.Length - at)
		{
			throw Malformed();
		}

		Memory<byte> field = message.AsMemory(at, length);
		at += length;

		return field;
	}

	private static IOException Malformed() => new("A message to or from the PAM helper is not as written.");
}
