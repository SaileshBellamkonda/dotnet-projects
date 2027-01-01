// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>CBC-DES privacy (RFC 3414 section 8), only when the options allow it.</summary>
internal sealed class UsmDesPrivacy : IUsmPrivacy
{
	/// <summary>Initializes the protocol with a salt counter that starts at a random value.</summary>
	public UsmDesPrivacy() => throw new NotImplementedException();

	/// <summary>Initializes the protocol with a given first value of the salt counter.</summary>
	public UsmDesPrivacy(ulong firstSalt) => throw new NotImplementedException();

	/// <inheritdoc/>
	public void NextSalt(int boots, Span<byte> salt) => throw new NotImplementedException();

	/// <inheritdoc/>
	public byte[] Encrypt(ReadOnlySpan<byte> localizedKey, int boots, int time, ReadOnlySpan<byte> salt, ReadOnlySpan<byte> plaintext) => throw new NotImplementedException();

	/// <inheritdoc/>
	public byte[] Decrypt(ReadOnlySpan<byte> localizedKey, int boots, int time, ReadOnlySpan<byte> salt, ReadOnlySpan<byte> ciphertext) => throw new NotImplementedException();
}
