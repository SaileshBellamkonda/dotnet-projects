// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.ThirdPartyExtension;

/// <summary>
/// A cipher under a private name: AES-256-GCM with the length field in clear and the sequence number mixed into the
/// nonce. It shows the contract and has not been reviewed; do not use it to protect anything.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SampleCipherAlgorithm : ISshCipherAlgorithm
{
	/// <inheritdoc/>
	public string Name => SampleNames.CIPHER;

	/// <inheritdoc/>
	public int KeyLength => 32;

	/// <inheritdoc/>
	public int IvLength => 12;

	/// <inheritdoc/>
	public int BlockSize => 16;

	/// <inheritdoc/>
	public SshCipherMacMode MacMode => SshCipherMacMode.Integrated;

	/// <inheritdoc/>
	public int TagLength => 16;

	/// <inheritdoc/>
	public SshPacketLengthEncoding LengthEncoding => SshPacketLengthEncoding.Clear;

	/// <inheritdoc/>
	public bool AlignsLengthField => false;

	/// <inheritdoc/>
	public bool ExposesNextIv => false;

	/// <inheritdoc/>
	public bool RequiresStrictKeyExchange => false;

	/// <inheritdoc/>
	public ISshPacketEncryptor CreateEncryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) => new SamplePacketCipher(key, iv);

	/// <inheritdoc/>
	public ISshPacketDecryptor CreateDecryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) => new SamplePacketCipher(key, iv);
}
