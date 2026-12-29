// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.BouncyCastleAlgorithms;

/// <summary>
/// <c>chacha20-poly1305</c>: draft-ietf-sshm-chacha20-poly1305-04 sections 5 to 7.
/// </summary>
/// <param name="name">
/// <c>chacha20-poly1305</c>, or the private name <c>chacha20-poly1305@openssh.com</c>, which section 1 of the draft calls
/// identical to it.
/// </param>
/// <remarks>
/// <para>
/// Specification: draft-ietf-sshm-chacha20-poly1305-04 sections 1 and 5 to 7.
/// </para>
/// </remarks>
internal sealed class ChaCha20Poly1305Cipher(string name) : ISshCipherAlgorithm
{
	/// <inheritdoc/>
	public string Name => name;

	/// <inheritdoc/>
	public int KeyLength => 64;

	/// <inheritdoc/>
	public int IvLength => 0;

	/// <inheritdoc/>
	public int BlockSize => 8;

	/// <inheritdoc/>
	public SshCipherMacMode MacMode => SshCipherMacMode.Integrated;

	/// <inheritdoc/>
	public int TagLength => 16;

	/// <inheritdoc/>
	public SshPacketLengthEncoding LengthEncoding => SshPacketLengthEncoding.EncryptedSeparately;

	/// <inheritdoc/>
	public bool AlignsLengthField => false;

	/// <inheritdoc/>
	public bool ExposesNextIv => false;

	/// <inheritdoc/>
	public bool RequiresStrictKeyExchange => true;

	/// <inheritdoc/>
	public ISshPacketEncryptor CreateEncryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) => new ChaCha20Poly1305PacketCipher(key);

	/// <inheritdoc/>
	public ISshPacketDecryptor CreateDecryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) => new ChaCha20Poly1305PacketCipher(key);
}
