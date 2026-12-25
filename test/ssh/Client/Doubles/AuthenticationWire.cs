// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Doubles;

/// <summary>
/// The answers of a server and the fields of a client, written and read field by field (RFC 4252 sections 5 to 9 and
/// RFC 4256 section 3), so that the tests do not rest on the code they test.
/// </summary>
internal static class AuthenticationWire
{
	public const byte REQUEST = 50;
	public const byte SUCCESS_NUMBER = 52;
	public const byte METHOD_60 = 60;
	public const byte METHOD_61 = 61;

	public static SshAuthenticationReply Success() => new() { Status = SshAuthenticationStatus.Success };

	public static SshAuthenticationReply Failure(params string[] methods) =>
		new() { Status = SshAuthenticationStatus.Failure, RemainingMethods = methods };

	public static SshAuthenticationReply Method(byte number, PeerDataWriter body) =>
		new() { Status = SshAuthenticationStatus.MethodMessage, Message = new SshMessage(number, body.ToArray()) };

	public static SshAuthenticationReply KeyAccepted(string algorithm, ReadOnlyMemory<byte> publicKey) =>
		Method(METHOD_60, new PeerDataWriter().WriteString(algorithm).WriteString(publicKey.Span));

	public static SshAuthenticationReply ChangeRequest(string prompt = "Your password has expired.") =>
		Method(METHOD_60, new PeerDataWriter().WriteString(prompt).WriteString(string.Empty));

	public static SshAuthenticationReply Questions(string name, string instruction, params (string Prompt, byte Echo)[] prompts)
	{
		PeerDataWriter body = Header(name, instruction, (uint)prompts.Length);

		foreach ((string prompt, byte echo) in prompts)
		{
			body.WriteString(prompt).WriteByte(echo);
		}

		return Method(METHOD_60, body);
	}

	/// <summary>Writes an information request up to its prompts, with a count that need not be true.</summary>
	public static PeerDataWriter Header(string name, string instruction, uint count) =>
		new PeerDataWriter().WriteString(name).WriteString(instruction).WriteString(string.Empty).WriteUInt32(count);

	/// <summary>Reads the fields of a <c>publickey</c> request.</summary>
	public static (bool IsSigned, string Algorithm, byte[] Key, byte[] Signature) PublicKey(ReadOnlyMemory<byte> fields)
	{
		PeerDataReader reader = new(fields);
		bool isSigned = reader.ReadBoolean();
		string algorithm = reader.ReadText();
		byte[] key = reader.ReadString().ToArray();

		return (isSigned, algorithm, key, isSigned ? reader.ReadString().ToArray() : []);
	}

	/// <summary>Reads the answers of an information response.</summary>
	public static string[] Answers(SshMessage response)
	{
		PeerDataReader reader = new(response.Body);
		string[] answers = new string[reader.ReadUInt32()];

		for (int index = 0; index < answers.Length; index++)
		{
			answers[index] = reader.ReadText();
		}

		return answers;
	}
}
