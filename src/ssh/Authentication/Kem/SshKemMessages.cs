// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Authentication;
using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Authentication.Kem;

/// <summary>
/// The messages of <c>publickey-kem</c> and the value that confirms a challenge, as both sides write and read them.
/// </summary>
/// <remarks>
/// <para>
/// Every message is read to its end: bytes after the last field are a protocol error. The confirmation covers the
/// session identifier and both payloads as they were sent, so it holds for one challenge of one connection.
/// </para>
/// <para>
/// Specification: draft-liu-sshm-kem-userauth-00 sections 4.1, 4.2 and 5.3.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshKemMessages
{
	/// <summary>The number of <c>SSH_MSG_USERAUTH_KEM_CHALLENGE</c>.</summary>
	public const byte CHALLENGE = 60;

	/// <summary>The number of <c>SSH_MSG_USERAUTH_KEM_RESPONSE</c>.</summary>
	public const byte RESPONSE = 61;

	/// <summary>The length of a shared secret and of a confirmation value.</summary>
	public const int SECRET_LENGTH = 32;

	/// <summary>Writes the fields of a request that follow the method name.</summary>
	/// <param name="algorithm">The algorithm name.</param>
	/// <param name="blob">The public key blob.</param>
	/// <returns>The fields.</returns>
	public static byte[] WriteRequestFields(string algorithm, ReadOnlySpan<byte> blob)
	{
		ArgumentNullException.ThrowIfNull(algorithm);
		ArrayBufferWriter<byte> buffer = new();
		SshDataWriter writer = new(buffer);
		writer.WriteString(algorithm);
		writer.WriteString(blob);

		return buffer.WrittenSpan.ToArray();
	}

	/// <summary>Reads the fields of a request that follow the method name.</summary>
	/// <param name="fields">The fields.</param>
	/// <returns>The algorithm name and a copy of the public key blob.</returns>
	/// <exception cref="SshException">Thrown when a field is missing or bytes follow the last one.</exception>
	public static (string Algorithm, ReadOnlyMemory<byte> Blob) ReadRequestFields(ReadOnlySpan<byte> fields)
	{
		SshDataReader reader = new(fields);
		string algorithm = reader.ReadText();
		byte[] blob = reader.ReadString().ToArray();
		Ended(reader.Remaining);

		return (algorithm, blob);
	}

	/// <summary>Writes a challenge.</summary>
	/// <param name="algorithm">The algorithm name of the request.</param>
	/// <param name="blob">The public key blob of the request.</param>
	/// <param name="ciphertext">The ciphertext.</param>
	/// <returns>The message.</returns>
	public static SshMessage WriteChallenge(string algorithm, ReadOnlySpan<byte> blob, ReadOnlySpan<byte> ciphertext)
	{
		ArgumentNullException.ThrowIfNull(algorithm);
		ArrayBufferWriter<byte> buffer = new();
		SshDataWriter writer = new(buffer);
		writer.WriteString(algorithm);
		writer.WriteString(blob);
		writer.WriteString(ciphertext);

		return new SshMessage(CHALLENGE, buffer.WrittenSpan.ToArray());
	}

	/// <summary>Reads a challenge.</summary>
	/// <param name="body">The body of the message.</param>
	/// <returns>Copies of its three fields.</returns>
	/// <exception cref="SshException">Thrown when a field is missing or bytes follow the last one.</exception>
	public static (string Algorithm, byte[] Blob, byte[] Ciphertext) ReadChallenge(ReadOnlySpan<byte> body)
	{
		SshDataReader reader = new(body);
		string algorithm = reader.ReadText();
		byte[] blob = reader.ReadString().ToArray();
		byte[] ciphertext = reader.ReadString().ToArray();
		Ended(reader.Remaining);

		return (algorithm, blob, ciphertext);
	}

	/// <summary>Writes a response.</summary>
	/// <param name="confirmation">The confirmation value.</param>
	/// <returns>The message.</returns>
	public static SshMessage WriteResponse(ReadOnlySpan<byte> confirmation)
	{
		ArrayBufferWriter<byte> buffer = new();
		SshDataWriter writer = new(buffer);
		writer.WriteString(confirmation);

		return new SshMessage(RESPONSE, buffer.WrittenSpan.ToArray());
	}

	/// <summary>Reads a response.</summary>
	/// <param name="body">The body of the message.</param>
	/// <returns>A copy of the confirmation value.</returns>
	/// <exception cref="SshException">Thrown when the value is missing or bytes follow it.</exception>
	public static byte[] ReadResponse(ReadOnlySpan<byte> body)
	{
		SshDataReader reader = new(body);
		byte[] confirmation = reader.ReadString().ToArray();
		Ended(reader.Remaining);

		return confirmation;
	}

	/// <summary>
	/// Computes <c>ca</c>: HMAC-SHA256, keyed with the shared secret, over a label, the session identifier, the request,
	/// the challenge and the number of the response.
	/// </summary>
	/// <param name="sharedSecret">The shared secret.</param>
	/// <param name="sessionId">The session identifier of the connection.</param>
	/// <param name="userName">The user name of the request.</param>
	/// <param name="serviceName">The service name of the request.</param>
	/// <param name="requestFields">The fields of the request after the method name.</param>
	/// <param name="challengeBody">The body of the challenge.</param>
	/// <returns>The confirmation value.</returns>
	public static byte[] Confirm(
		ReadOnlySpan<byte> sharedSecret,
		ReadOnlySpan<byte> sessionId,
		string userName,
		string serviceName,
		ReadOnlyMemory<byte> requestFields,
		ReadOnlySpan<byte> challengeBody)
	{
		ArgumentNullException.ThrowIfNull(userName);
		ArgumentNullException.ThrowIfNull(serviceName);
		SshMessage request = SshAuthenticationMessages.Request(new SshAuthenticationRequest
		{
			UserName = userName,
			ServiceName = serviceName,
			MethodName = SshKemAlgorithmNames.METHOD,
			MethodFields = requestFields,
		});

		ArrayBufferWriter<byte> input = new();
		input.Write("ssh-publickey-kem-client-auth"u8);
		SshDataWriter writer = new(input);
		writer.WriteString(sessionId);
		input.Write([request.Number]);
		input.Write(request.Body.Span);
		input.Write([CHALLENGE]);
		input.Write(challengeBody);
		input.Write([RESPONSE]);

		return HMACSHA256.HashData(sharedSecret, input.WrittenSpan);
	}

	// Gap EXP-G27.
	internal static SshDisconnectedException Violation(string message) => new(message) { DisconnectReason = SshDisconnectReason.ProtocolError };

	private static void Ended(int remaining)
	{
		if (remaining != 0)
		{
			throw Violation("A message of publickey-kem has bytes after its last field.");
		}
	}
}
