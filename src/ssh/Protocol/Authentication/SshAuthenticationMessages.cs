// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Binary;
using System.Text;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Protocol.Authentication;

/// <summary>
/// The messages of the <c>ssh-userauth</c> service.
/// </summary>
/// <remarks>
/// <para>
/// Every Parse method reads a message that a peer sent. It throws <see cref="SshException"/> with
/// <see cref="SshDisconnectReason.ProtocolError"/> when the number is another one, a field goes beyond the data, a count
/// promises more items than the data can hold or bytes are left over, and it does so before anything of a declared size
/// is allocated.
/// </para>
/// <para>
/// The numbers 60 to 79 mean what the method of the outstanding request says, so the caller knows which method is
/// running before it reads one.
/// </para>
/// <para>
/// Specification: RFC 4252 sections 5 to 8; RFC 4256 sections 3 and 5.
/// </para>
/// </remarks>
public static class SshAuthenticationMessages
{
	// The numbers from 60 are read by the method that is running (RFC 4252 section 6).
	private const byte PUBLIC_KEY_OK = 60;
	// Gap AUT-G3.
	private const byte PASSWORD_CHANGE_REQUEST = 60;
	private const byte INFORMATION_REQUEST = 60;
	private const byte INFORMATION_RESPONSE = 61;

	/// <summary>Builds SSH_MSG_USERAUTH_REQUEST.</summary>
	/// <param name="request">The request.</param>
	/// <returns>The message.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> or its user name is <see langword="null"/>.</exception>
	public static SshMessage Request(SshAuthenticationRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(request.UserName, nameof(request));
		// Sized for the whole request, so that no copy of a secret is left behind by the buffer growing.
		int names = Encoding.UTF8.GetByteCount(request.UserName) + Encoding.UTF8.GetByteCount(request.ServiceName) + Encoding.UTF8.GetByteCount(request.MethodName);
		ArrayBufferWriter<byte> body = new(checked((3 * sizeof(uint)) + names + request.MethodFields.Length + 1));
		SshDataWriter writer = new(body);
		writer.WriteString(request.UserName);
		writer.WriteString(request.ServiceName);
		writer.WriteString(request.MethodName);
		body.Write(request.MethodFields.Span);

		return new SshMessage(SshMessageNumbers.USERAUTH_REQUEST, body.WrittenMemory);
	}

	/// <summary>Reads SSH_MSG_USERAUTH_REQUEST. The fields of the method are not read.</summary>
	/// <param name="message">The message.</param>
	/// <returns>The request.</returns>
	/// <exception cref="SshException">Thrown when the message is not a well-formed request.</exception>
	public static SshAuthenticationRequest ParseRequest(SshMessage message)
	{
		SshDataReader reader = Open(message, SshMessageNumbers.USERAUTH_REQUEST);
		ReadOnlySpan<byte> userName = reader.ReadString();
		string serviceName = reader.ReadName();
		string methodName = reader.ReadName();

		// The fields can hold a password, so they stay in the buffer of the message and are not copied.
		return new SshAuthenticationRequest
		{
			UserName = SshAuthenticationText.TryDecode(userName),
			ServiceName = serviceName,
			MethodName = methodName,
			MethodFields = message.Body[^reader.Remaining..],
		};
	}

	/// <summary>Builds SSH_MSG_USERAUTH_FAILURE.</summary>
	/// <param name="methods">The methods that can continue.</param>
	/// <param name="partialSuccess">Whether the request succeeded and more is needed.</param>
	/// <returns>The message.</returns>
	public static SshMessage Failure(IReadOnlyList<string> methods, bool partialSuccess)
	{
		ArrayBufferWriter<byte> body = new();
		SshDataWriter writer = new(body);
		writer.WriteNameList(methods);
		writer.WriteBoolean(partialSuccess);

		return new SshMessage(SshMessageNumbers.USERAUTH_FAILURE, body.WrittenMemory);
	}

	/// <summary>Reads SSH_MSG_USERAUTH_FAILURE.</summary>
	/// <param name="message">The message.</param>
	/// <returns>The failure.</returns>
	/// <exception cref="SshException">Thrown when the message is not a well-formed failure.</exception>
	public static SshAuthenticationFailure ParseFailure(SshMessage message)
	{
		SshDataReader reader = Open(message, SshMessageNumbers.USERAUTH_FAILURE);
		SshAuthenticationFailure failure = new() { Methods = reader.ReadNameList(), PartialSuccess = reader.ReadBoolean() };
		SshAuthenticationText.RequireEnd(reader.Remaining);

		return failure;
	}

	/// <summary>Builds SSH_MSG_USERAUTH_SUCCESS.</summary>
	/// <returns>The message.</returns>
	public static SshMessage Success() => new(SshMessageNumbers.USERAUTH_SUCCESS, ReadOnlyMemory<byte>.Empty);

	/// <summary>Checks SSH_MSG_USERAUTH_SUCCESS, which has no fields.</summary>
	/// <param name="message">The message.</param>
	/// <exception cref="SshException">Thrown when the message is not a success without fields.</exception>
	public static void ParseSuccess(SshMessage message) => SshAuthenticationText.RequireEnd(Open(message, SshMessageNumbers.USERAUTH_SUCCESS).Remaining);

	/// <summary>Builds SSH_MSG_USERAUTH_BANNER.</summary>
	/// <param name="message">The text, with lines separated by CR LF.</param>
	/// <param name="languageTag">The language of the text.</param>
	/// <returns>The message.</returns>
	public static SshMessage Banner(string message, string languageTag = "") => new(SshMessageNumbers.USERAUTH_BANNER, Texts(message, languageTag));

	/// <summary>Reads SSH_MSG_USERAUTH_BANNER.</summary>
	/// <param name="message">The message.</param>
	/// <returns>The banner.</returns>
	/// <exception cref="SshException">Thrown when the message is not a well-formed banner.</exception>
	public static SshAuthenticationBanner ParseBanner(SshMessage message)
	{
		SshDataReader reader = Open(message, SshMessageNumbers.USERAUTH_BANNER);
		SshAuthenticationBanner banner = new() { Message = reader.ReadText(), LanguageTag = reader.ReadText() };
		SshAuthenticationText.RequireEnd(reader.Remaining);

		return banner;
	}

	/// <summary>Builds SSH_MSG_USERAUTH_PK_OK.</summary>
	/// <param name="algorithm">The algorithm of the query.</param>
	/// <param name="publicKey">The key blob of the query.</param>
	/// <returns>The message.</returns>
	public static SshMessage PublicKeyAccepted(string algorithm, ReadOnlyMemory<byte> publicKey)
	{
		ArrayBufferWriter<byte> body = new();
		SshDataWriter writer = new(body);
		writer.WriteString(algorithm);
		writer.WriteString(publicKey.Span);

		return new SshMessage(PUBLIC_KEY_OK, body.WrittenMemory);
	}

	/// <summary>Reads SSH_MSG_USERAUTH_PK_OK.</summary>
	/// <param name="message">The message.</param>
	/// <returns>The algorithm and the key, without a signature.</returns>
	/// <exception cref="SshException">Thrown when the message is not a well-formed answer to a query.</exception>
	public static SshPublicKeyFields ParsePublicKeyAccepted(SshMessage message)
	{
		SshDataReader reader = Open(message, PUBLIC_KEY_OK);
		SshPublicKeyFields fields = new() { Algorithm = reader.ReadName(), PublicKey = reader.ReadString().ToArray() };
		SshAuthenticationText.RequireEnd(reader.Remaining);

		return fields;
	}

	/// <summary>Builds SSH_MSG_USERAUTH_PASSWD_CHANGEREQ.</summary>
	/// <param name="prompt">The text to show the user.</param>
	/// <param name="languageTag">The language of the text.</param>
	/// <returns>The message.</returns>
	public static SshMessage PasswordChangeRequest(string prompt, string languageTag = "") => new(PASSWORD_CHANGE_REQUEST, Texts(prompt, languageTag));

	/// <summary>Reads SSH_MSG_USERAUTH_PASSWD_CHANGEREQ.</summary>
	/// <param name="message">The message.</param>
	/// <returns>The request for a new password.</returns>
	/// <exception cref="SshException">Thrown when the message is not a well-formed change request.</exception>
	public static SshPasswordChangeRequest ParsePasswordChangeRequest(SshMessage message)
	{
		SshDataReader reader = Open(message, PASSWORD_CHANGE_REQUEST);
		SshPasswordChangeRequest request = new() { Prompt = reader.ReadText(), LanguageTag = reader.ReadText() };
		SshAuthenticationText.RequireEnd(reader.Remaining);

		return request;
	}

	/// <summary>Builds SSH_MSG_USERAUTH_INFO_REQUEST.</summary>
	/// <param name="round">The name, the instruction and the prompts.</param>
	/// <param name="languageTag">The language tag, which is deprecated and best left empty.</param>
	/// <returns>The message.</returns>
	/// <exception cref="ArgumentException">Thrown when a prompt is empty.</exception>
	public static SshMessage InformationRequest(SshPromptRound round, string languageTag = "")
	{
		ArgumentNullException.ThrowIfNull(round);
		ArrayBufferWriter<byte> body = new();
		SshDataWriter writer = new(body);
		writer.WriteString(round.Name);
		writer.WriteString(round.Instruction);
		writer.WriteString(languageTag);
		writer.WriteUInt32((uint)round.Prompts.Count);

		foreach (SshPrompt prompt in round.Prompts)
		{
			ArgumentException.ThrowIfNullOrEmpty(prompt.Text, nameof(round));
			writer.WriteString(prompt.Text);
			writer.WriteBoolean(prompt.Echo);
		}

		return new SshMessage(INFORMATION_REQUEST, body.WrittenMemory);
	}

	/// <summary>Reads SSH_MSG_USERAUTH_INFO_REQUEST.</summary>
	/// <param name="message">The message.</param>
	/// <returns>The round of prompts. Its texts are untrusted.</returns>
	/// <exception cref="SshException">Thrown when the message is not well formed or a prompt is empty.</exception>
	public static SshPromptRound ParseInformationRequest(SshMessage message)
	{
		SshDataReader reader = Open(message, INFORMATION_REQUEST);
		string name = reader.ReadText();
		string instruction = reader.ReadText();
		_ = reader.ReadText();

		// A prompt is a string that is not empty and a flag, so the count cannot pass what the rest of the message holds.
		// Gap AUT-G7.
		int count = SshAuthenticationText.Count(reader.ReadUInt32(), reader.Remaining, sizeof(uint) + 2);
		SshPrompt[] prompts = new SshPrompt[count];

		for (int index = 0; index < count; index++)
		{
			string text = reader.ReadText();

			// Gap AUT-G8.
			if (text.Length == 0)
			{
				throw SshAuthenticationText.Refused("A prompt is empty.");
			}

			prompts[index] = new SshPrompt(text, reader.ReadBoolean());
		}

		SshAuthenticationText.RequireEnd(reader.Remaining);

		return new SshPromptRound { Name = name, Instruction = instruction, Prompts = prompts };
	}

	/// <summary>Builds SSH_MSG_USERAUTH_INFO_RESPONSE.</summary>
	/// <param name="responses">The answers in the order of the prompts. The caller clears them.</param>
	/// <returns>The message, which holds the answers.</returns>
	public static SshMessage InformationResponse(IReadOnlyList<char[]> responses)
	{
		ArgumentNullException.ThrowIfNull(responses);
		int length = sizeof(uint);

		foreach (char[] response in responses)
		{
			ArgumentNullException.ThrowIfNull(response, nameof(responses));
			length = checked(length + SshAuthenticationText.Length(response));
		}

		// The answers are secrets, so they are written once, into an array of exactly their size.
		byte[] body = GC.AllocateArray<byte>(length, pinned: true);
		BinaryPrimitives.WriteUInt32BigEndian(body, (uint)responses.Count);
		int written = sizeof(uint);

		foreach (char[] response in responses)
		{
			written += SshAuthenticationText.Write(response, body.AsSpan(written));
		}

		return new SshMessage(INFORMATION_RESPONSE, body);
	}

	/// <summary>Reads SSH_MSG_USERAUTH_INFO_RESPONSE.</summary>
	/// <param name="message">The message.</param>
	/// <returns>The answers in order. The caller clears them.</returns>
	/// <exception cref="SshException">Thrown when the message is not a well-formed response.</exception>
	public static IReadOnlyList<char[]> ParseInformationResponse(SshMessage message)
	{
		SshDataReader reader = Open(message, INFORMATION_RESPONSE);
		int count = SshAuthenticationText.Count(reader.ReadUInt32(), reader.Remaining, sizeof(uint));
		char[][] responses = new char[count][];

		try
		{
			for (int index = 0; index < count; index++)
			{
				responses[index] = SshAuthenticationText.TryDecodeSecret(reader.ReadString())
					?? throw SshAuthenticationText.Refused("An answer is not UTF-8.");
			}

			SshAuthenticationText.RequireEnd(reader.Remaining);
		}
		catch (SshException)
		{
			foreach (char[]? response in responses)
			{
				Array.Clear(response ?? []);
			}

			throw;
		}

		return responses;
	}

	private static SshDataReader Open(SshMessage message, byte number) => message.Number == number
		? new SshDataReader(message.Body.Span)
		: throw SshAuthenticationText.Refused($"Message {message.Number} is not the expected one.");

	/// <summary>Writes a message of a text and its language tag.</summary>
	private static ReadOnlyMemory<byte> Texts(string text, string languageTag)
	{
		ArrayBufferWriter<byte> body = new();
		SshDataWriter writer = new(body);
		writer.WriteString(text);
		writer.WriteString(languageTag);

		return body.WrittenMemory;
	}
}
