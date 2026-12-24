// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Extensions.Experimental.PreAuthentication;

// The entries of the two comments and the response to a challenge.
// Specification: draft-gutmann-ssh-preauth-06 section 3; EXP-G13 and EXP-G14 are the choices where it says nothing.
internal static class SshPreAuthenticationProof
{
	public const string CHALLENGE_PREFIX = "C=";

	public const string RESPONSE_PREFIX = "R=";

	// 64 bits, which base64 without padding writes in 11 characters.
	public const int CHALLENGE_LENGTH = 8;

	public const int CHALLENGE_TEXT_LENGTH = 11;

	// The first 8 bytes of the HMAC.
	private const int RESPONSE_LENGTH = 8;

	// The first entry of a comment; the others follow commas.
	public static string FirstEntry(string? comments) => comments?.Split(',')[0] ?? string.Empty;

	public static string Encode(ReadOnlySpan<byte> bytes) => Convert.ToBase64String(bytes).TrimEnd('=');

	// HMAC-SHA256 of the challenge as sent, keyed with SHA-256 of string challenge, string secret.
	public static string Respond(string challenge, ReadOnlySpan<byte> secret)
	{
		// Large enough from the start, so that no copy of the secret is left behind by growing.
		ArrayBufferWriter<byte> input = new(sizeof(int) + challenge.Length + sizeof(int) + secret.Length);
		SshDataWriter writer = new(input);
		writer.WriteString(challenge);
		writer.WriteString(secret);
		Span<byte> key = stackalloc byte[SHA256.HashSizeInBytes];
		Span<byte> proof = stackalloc byte[HMACSHA256.HashSizeInBytes];

		try
		{
			SHA256.HashData(input.WrittenSpan, key);
			HMACSHA256.HashData(key, Encoding.ASCII.GetBytes(challenge), proof);

			return Encode(proof[..RESPONSE_LENGTH]);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(key);
			input.Clear();
		}
	}
}
