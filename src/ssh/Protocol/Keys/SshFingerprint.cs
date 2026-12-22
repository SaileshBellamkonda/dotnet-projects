// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>Fingerprints of public keys.</summary>
/// <remarks>
/// <para>
/// The input is the public key blob, or what a plug-in key type gives as its fingerprint input.
/// </para>
/// <para>
/// Specification: RFC 4716 section 4; RFC 6594 section 4.1.
/// </para>
/// </remarks>
public static class SshFingerprint
{
	/// <summary>Gets the fingerprint this library shows, logs and compares: the SHA-256 one.</summary>
	/// <param name="input">The fingerprint input of the key.</param>
	/// <returns>What <see cref="Sha256"/> returns for the input.</returns>
	public static string Compute(ReadOnlySpan<byte> input) => throw new NotImplementedException();

	/// <summary>Gets the SHA-256 fingerprint.</summary>
	/// <param name="input">The fingerprint input of the key.</param>
	/// <returns><c>SHA256:</c> followed by the digest in base64 without padding.</returns>
	public static string Sha256(ReadOnlySpan<byte> input) => throw new NotImplementedException();

	/// <summary>Gets the MD5 fingerprint, for tools that still print it. It is not used for any trust decision.</summary>
	/// <param name="input">The fingerprint input of the key.</param>
	/// <returns>The 16 octets of the digest in hexadecimal, separated by colons.</returns>
	public static string Md5(ReadOnlySpan<byte> input) => throw new NotImplementedException();
}
