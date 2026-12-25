// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Text;

namespace GoldBull.Ssh.Protocol.Authentication;

/// <summary>
/// The texts of the authentication messages: names and answers in UTF-8, secrets among them in arrays that can be
/// cleared, and the checks every reader makes.
/// </summary>
/// <remarks>Specification: RFC 4252 sections 5 and 8; RFC 4256 section 3.4.</remarks>
internal static class SshAuthenticationText
{
	private static readonly UTF8Encoding _strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	public static SshException Refused(string message) => new(message) { DisconnectReason = SshDisconnectReason.ProtocolError };

	/// <summary>Refuses a message or fields that go on after the last field.</summary>
	public static void RequireEnd(int remaining)
	{
		if (remaining != 0)
		{
			throw Refused("There are bytes after the last field.");
		}
	}

	/// <summary>Judges a count of items from the peer by the bytes that are left, before anything is made for them.</summary>
	public static int Count(uint count, int remaining, int smallestItem) =>
		count <= (uint)(remaining / smallestItem) ? (int)count : throw Refused("A count goes beyond the data.");

	/// <summary>Decodes a text that is no secret; <see langword="null"/> when it is not UTF-8.</summary>
	public static string? TryDecode(ReadOnlySpan<byte> bytes)
	{
		try
		{
			return _strict.GetString(bytes);
		}
		catch (DecoderFallbackException)
		{
			return null;
		}
	}

	/// <summary>Decodes a secret into an array of its own, which can be cleared; <see langword="null"/> when it is not UTF-8.</summary>
	public static char[]? TryDecodeSecret(ReadOnlySpan<byte> bytes)
	{
		try
		{
			char[] text = GC.AllocateArray<char>(_strict.GetCharCount(bytes), pinned: true);
			_strict.GetChars(bytes, text);

			return text;
		}
		catch (DecoderFallbackException)
		{
			return null;
		}
	}

	/// <summary>Gets the bytes a text takes as a string field.</summary>
	/// <exception cref="ArgumentException">Thrown when the text holds half a surrogate pair.</exception>
	public static int Length(ReadOnlySpan<char> text) => sizeof(uint) + _strict.GetByteCount(text);

	/// <summary>Writes a text as a string field and returns how many bytes that took.</summary>
	public static int Write(ReadOnlySpan<char> text, Span<byte> destination)
	{
		int length = _strict.GetBytes(text, destination[sizeof(uint)..]);
		BinaryPrimitives.WriteUInt32BigEndian(destination, (uint)length);

		return sizeof(uint) + length;
	}
}
