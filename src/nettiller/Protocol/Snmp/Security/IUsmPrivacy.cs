// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>One privacy protocol. It holds the local integer of the salt, so one instance serves all messages under a key.</summary>
internal interface IUsmPrivacy
{
	/// <summary>Writes the salt of the next message, which no earlier message had.</summary>
	/// <param name="boots">The engine boots of the sender.</param>
	/// <param name="salt">The eight octets of the salt.</param>
	void NextSalt(int boots, Span<byte> salt);

	/// <summary>Encrypts a scoped PDU.</summary>
	/// <param name="localizedKey">The localized privacy key, of which the first 16 octets are used.</param>
	/// <param name="boots">The engine boots of the message.</param>
	/// <param name="time">The engine time of the message.</param>
	/// <param name="salt">The salt of the message.</param>
	/// <param name="plaintext">The scoped PDU.</param>
	byte[] Encrypt(ReadOnlySpan<byte> localizedKey, int boots, int time, ReadOnlySpan<byte> salt, ReadOnlySpan<byte> plaintext);

	/// <summary>Decrypts a scoped PDU. Padding stays on the result.</summary>
	byte[] Decrypt(ReadOnlySpan<byte> localizedKey, int boots, int time, ReadOnlySpan<byte> salt, ReadOnlySpan<byte> ciphertext);
}
