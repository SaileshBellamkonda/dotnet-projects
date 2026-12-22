// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>Private key files in the PKCS#8 text form.</summary>
/// <remarks>
/// <para>
/// An encrypted file uses PBES2 with AES-256-CBC and PBKDF2 with HMAC-SHA-256. No other private key format is read.
/// </para>
/// <para>
/// Specification: RFC 7468 sections 10 and 11.
/// </para>
/// </remarks>
public static class SshPrivateKeyFile
{
	/// <summary>Reads a key from the text of a file.</summary>
	/// <param name="text">The whole file.</param>
	/// <param name="registry">The key types.</param>
	/// <param name="passphrase">The passphrase; empty for an unencrypted file.</param>
	/// <param name="options">The bounds; <see langword="null"/> for the defaults.</param>
	/// <returns>The key, which the caller disposes.</returns>
	/// <exception cref="SshKeyException">
	/// Thrown with <see cref="SshKeyFailure.Passphrase"/> when the passphrase is missing or wrong, and with another
	/// failure when the file is damaged, too large or of a form that is not supported.
	/// </exception>
	public static ISshPrivateKey Parse(ReadOnlySpan<char> text, ISshRegistry registry, ReadOnlySpan<char> passphrase = default, SshKeyFileOptions? options = null) =>
		throw new NotImplementedException();

	/// <summary>Writes a key as the text of a file.</summary>
	/// <param name="key">The key.</param>
	/// <param name="options">The passphrase or the request for an unencrypted file.</param>
	/// <returns>The text.</returns>
	/// <exception cref="ArgumentException">Thrown when there is no passphrase and no request for an unencrypted file.</exception>
	public static string Write(ISshPrivateKey key, SshPrivateKeyWriteOptions options) => throw new NotImplementedException();

	/// <summary>Writes a key to a file that only its owner can read, replacing a file that is there.</summary>
	/// <param name="path">The path of the file.</param>
	/// <param name="key">The key.</param>
	/// <param name="options">The passphrase or the request for an unencrypted file.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the file is written.</returns>
	/// <exception cref="ArgumentException">Thrown when there is no passphrase and no request for an unencrypted file.</exception>
	public static ValueTask WriteFileAsync(string path, ISshPrivateKey key, SshPrivateKeyWriteOptions options, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();
}
