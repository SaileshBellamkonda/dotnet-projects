// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Protocol.KeyExchange;

/// <summary>
/// The messages of the built-in methods, whose fields are all strings, and the round trip that the elliptic curve and
/// hybrid methods share: one string each way, and a signed reply.
/// </summary>
/// <remarks>Specification: RFC 4253 section 8; RFC 5656 section 4; RFC 10042 sections 2.1 and 2.5.</remarks>
internal static class SshExchangeMessages
{
	private const byte INIT = 30;
	private const byte REPLY = 31;

	/// <summary>Gets the declarations of a method with one init of the client and one reply of the server.</summary>
	public static IReadOnlyList<SshMessageDeclaration> InitAndReply { get; } =
		[new(INIT, SentByServer: false, MaximumCount: 1), new(REPLY, SentByServer: true, MaximumCount: 1)];

	/// <summary>Writes values as strings, one after another.</summary>
	public static byte[] Strings(params ReadOnlySpan<ReadOnlyMemory<byte>> values)
	{
		ArrayBufferWriter<byte> buffer = new();
		SshDataWriter writer = new(buffer);

		foreach (ReadOnlyMemory<byte> value in values)
		{
			writer.WriteString(value.Span);
		}

		return buffer.WrittenSpan.ToArray();
	}

	/// <summary>Receives the message with a number and the strings it holds.</summary>
	/// <exception cref="SshException">
	/// Thrown with <see cref="SshDisconnectReason.ProtocolError"/> for another message, too few strings or bytes after
	/// them.
	/// </exception>
	public static async ValueTask<ReadOnlyMemory<byte>[]> ReceiveAsync(
		ISshKeyExchangeContext context,
		byte number,
		int count,
		CancellationToken cancellationToken)
	{
		SshMessage message = await context.ReceiveAsync(cancellationToken).ConfigureAwait(false);

		if (message.Number != number)
		{
			throw new SshException($"Message {number} of the key exchange was expected.") { DisconnectReason = SshDisconnectReason.ProtocolError };
		}

		SshDataReader reader = new(message.Body.Span);
		ReadOnlyMemory<byte>[] values = new ReadOnlyMemory<byte>[count];

		for (int index = 0; index < count; index++)
		{
			values[index] = reader.ReadString().ToArray();
		}

		return reader.Remaining == 0
			? values
			: throw new SshException("A key exchange message has bytes after its last field.") { DisconnectReason = SshDisconnectReason.ProtocolError };
	}

	/// <summary>Makes the failure of an exchange.</summary>
	public static SshException Failed(string message, Exception? cause = null) =>
		// Gaps TRN-G31, TRN-G38, TRN-G39.
		new(message, cause) { DisconnectReason = SshDisconnectReason.KeyExchangeFailed };

	/// <summary>Sends the client's value and reads the reply.</summary>
	/// <param name="context">The connection's side of the exchange.</param>
	/// <param name="method">The method that runs.</param>
	/// <param name="value">What the client sends.</param>
	/// <param name="agree">Gets the raw shared secret from what the server answered.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the result of the exchange.</returns>
	public static async ValueTask<SshKeyExchangeResult> RunClientAsync(
		ISshClientKeyExchangeContext context,
		ISshKeyExchangeAlgorithm method,
		ReadOnlyMemory<byte> value,
		Func<ReadOnlyMemory<byte>, byte[]> agree,
		CancellationToken cancellationToken)
	{
		await context.SendAsync(new SshMessage(INIT, Strings(value)), cancellationToken).ConfigureAwait(false);
		ReadOnlyMemory<byte>[] reply = await ReceiveAsync(context, REPLY, 3, cancellationToken).ConfigureAwait(false);
		(ReadOnlyMemory<byte> hostKey, ReadOnlyMemory<byte> answer, ReadOnlyMemory<byte> signature) = (reply[0], reply[1], reply[2]);
		byte[] secret = agree(answer);

		try
		{
			byte[] hash = new byte[method.Hash.HashLength];
			context.ComputeExchangeHash(Strings(hostKey, value, answer), secret, hash);

			return new SshKeyExchangeResult { SharedSecret = secret, ExchangeHash = hash, HostKeyBlob = hostKey, HostKeySignature = signature };
		}
		catch
		{
			CryptographicOperations.ZeroMemory(secret);

			throw;
		}
	}

	/// <summary>Reads the client's value and answers it with a signed reply.</summary>
	/// <param name="context">The connection's side of the exchange.</param>
	/// <param name="method">The method that runs.</param>
	/// <param name="respond">Gets the server's answer and the raw shared secret from what the client sent.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the result of the exchange.</returns>
	public static async ValueTask<SshKeyExchangeResult> RunServerAsync(
		ISshServerKeyExchangeContext context,
		ISshKeyExchangeAlgorithm method,
		Func<ReadOnlyMemory<byte>, (byte[] Answer, byte[] Secret)> respond,
		CancellationToken cancellationToken)
	{
		ReadOnlyMemory<byte> value = (await ReceiveAsync(context, INIT, 1, cancellationToken).ConfigureAwait(false))[0];
		(byte[] answer, byte[] secret) = respond(value);

		try
		{
			byte[] hash = new byte[method.Hash.HashLength];
			context.ComputeExchangeHash(Strings(context.HostKeyBlob, value, answer), secret, hash);
			ReadOnlyMemory<byte> signature = await context.SignExchangeHashAsync(hash, cancellationToken).ConfigureAwait(false);
			await context.SendAsync(new SshMessage(REPLY, Strings(context.HostKeyBlob, answer, signature)), cancellationToken).ConfigureAwait(false);

			return new SshKeyExchangeResult { SharedSecret = secret, ExchangeHash = hash };
		}
		catch
		{
			CryptographicOperations.ZeroMemory(secret);

			throw;
		}
	}
}
