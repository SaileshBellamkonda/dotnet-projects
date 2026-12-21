// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Algorithms;

/// <summary>
/// A cipher: its shape, and the objects that protect the packets of one direction.
/// </summary>
/// <remarks>
/// <para>
/// A cipher can be used with a separate MAC or authenticate by itself. A host does not start with a cipher that
/// declares no block size, or that authenticates by itself and declares no tag length.
/// </para>
/// <para>
/// Packet protection is synchronous, because it runs for every packet on the data path.
/// </para>
/// <para>
/// Specification: RFC 4253 sections 6 and 6.3; RFC 4344 section 4; RFC 5647 section 7.
/// </para>
/// </remarks>
public interface ISshCipherAlgorithm : ISshAlgorithm
{
	/// <summary>Gets the length of the key.</summary>
	/// <value>In bytes. A cipher that uses two keys declares both together.</value>
	int KeyLength { get; }

	/// <summary>Gets the length of the initial IV.</summary>
	/// <value>In bytes; zero when the cipher derives none.</value>
	int IvLength { get; }

	/// <summary>Gets the block size.</summary>
	/// <value>
	/// In bytes. Padding aligns a packet to it, or to 8 when it is smaller, and it limits how much is encrypted under
	/// one key.
	/// </value>
	/// <remarks>
	/// Specification: RFC 4253 section 6; RFC 4344 section 3.2.
	/// </remarks>
	int BlockSize { get; }

	/// <summary>Gets how the cipher relates to the MAC.</summary>
	/// <value>Whether a MAC is negotiated beside it.</value>
	SshCipherMacMode MacMode { get; }

	/// <summary>Gets the length of the authentication tag the cipher adds to a packet.</summary>
	/// <value>In bytes; zero with <see cref="SshCipherMacMode.Separate"/>.</value>
	int TagLength { get; }

	/// <summary>Gets how the packet length field travels.</summary>
	/// <value>This also decides what an error in the length is reported as.</value>
	SshPacketLengthEncoding LengthEncoding { get; }

	/// <summary>Gets a value that indicates whether the length field counts toward the block alignment.</summary>
	/// <value><see langword="true"/> when it does, as in RFC 4253; AES-GCM leaves it out.</value>
	bool AlignsLengthField { get; }

	/// <summary>Gets a value that indicates whether an observer can see the IV of the next packet.</summary>
	/// <value>
	/// <see langword="true"/> for CBC, where the libraries send an ignored message before data.
	/// </value>
	/// <remarks>
	/// Specification: RFC 4251 section 9.3.1.
	/// </remarks>
	bool ExposesNextIv { get; }

	/// <summary>Gets a value that indicates whether the cipher is safe only with strict key exchange.</summary>
	/// <value>
	/// <see langword="true"/> when an attacker could remove packets unnoticed without it. A host that turns strict key
	/// exchange off reports such a cipher at start.
	/// </value>
	/// <remarks>
	/// Specification: draft-ietf-sshm-chacha20-poly1305-04 section 10.
	/// </remarks>
	bool RequiresStrictKeyExchange { get; }

	/// <summary>Creates the object that encrypts the packets one side sends.</summary>
	/// <param name="key">The key, <see cref="KeyLength"/> bytes.</param>
	/// <param name="iv">The initial IV, <see cref="IvLength"/> bytes.</param>
	/// <returns>A new encryptor, which the caller owns and disposes.</returns>
	/// <remarks>
	/// The buffers are valid only during the call. The encryptor copies what it needs and zeroes its copies when it is
	/// disposed; the caller zeroes its own.
	/// </remarks>
	ISshPacketEncryptor CreateEncryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv);

	/// <summary>Creates the object that decrypts the packets one side receives.</summary>
	/// <param name="key">The key, <see cref="KeyLength"/> bytes.</param>
	/// <param name="iv">The initial IV, <see cref="IvLength"/> bytes.</param>
	/// <returns>A new decryptor, which the caller owns and disposes.</returns>
	/// <remarks>
	/// The buffers are handled as for <see cref="CreateEncryptor"/>.
	/// </remarks>
	ISshPacketDecryptor CreateDecryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv);
}
