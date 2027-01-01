// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>AES-CFB128 privacy (RFC 3826).</summary>
internal sealed class UsmAesPrivacy : IUsmPrivacy
{
	/// <summary>Initializes the protocol with a salt counter that starts at a random value.</summary>
	public UsmAesPrivacy() => throw new NotImplementedException();

	/// <summary>Initializes the protocol with a given first value of the salt counter.</summary>
	public UsmAesPrivacy(ulong firstSalt) => throw new NotImplementedException();

	/// <summary>Runs CFB with 128-bit feedback; the last block may be short.</summary>
	public static byte[] Cfb128(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv, ReadOnlySpan<byte> data, bool encrypt) => throw new NotImplementedException();

	/// <inheritdoc/>
	public void NextSalt(int boots, Span<byte> salt) => throw new NotImplementedException();

	/// <inheritdoc/>
	public byte[] Encrypt(ReadOnlySpan<byte> localizedKey, int boots, int time, ReadOnlySpan<byte> salt, ReadOnlySpan<byte> plaintext) => throw new NotImplementedException();

	/// <inheritdoc/>
	public byte[] Decrypt(ReadOnlySpan<byte> localizedKey, int boots, int time, ReadOnlySpan<byte> salt, ReadOnlySpan<byte> ciphertext) => throw new NotImplementedException();
}
