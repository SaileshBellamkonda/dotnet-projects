// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Ssh.Signatures;

/// <summary>
/// Signs data with an SSH key into a detached signature file, and verifies such files.
/// </summary>
/// <remarks>
/// <para>
/// The file is armored text between <c>-----BEGIN SSH SIGNATURE-----</c> and <c>-----END SSH SIGNATURE-----</c>, written
/// with LF line ends and base64 wrapped at 76 characters. The data is hashed as it is read, so its size does not bound
/// the memory; its bytes are not changed, line ends included.
/// </para>
/// <para>
/// Specification: draft-ietf-sshm-sshsig-format-00 sections 3, 4, 5 and 7.
/// </para>
/// </remarks>
public static class SshSignatureFile
{
	/// <summary>Signs data.</summary>
	/// <param name="message">The data, read to its end.</param>
	/// <param name="signer">The signer.</param>
	/// <param name="signatureNamespace">What the signature is for, which a verifier has to expect.</param>
	/// <param name="hashAlgorithm">
	/// <see cref="HashAlgorithmName.SHA256"/> or <see cref="HashAlgorithmName.SHA512"/>, or <see langword="null"/> for
	/// SHA-512.
	/// </param>
	/// <param name="algorithm">
	/// One of the algorithms of the signer, or <see langword="null"/> for its first. An RSA key signs with
	/// <c>rsa-sha2-256</c> or <c>rsa-sha2-512</c>, never <c>ssh-rsa</c>.
	/// </param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the signature file.</returns>
	/// <exception cref="ArgumentException">
	/// Thrown when the namespace is empty or a hash or signature algorithm is not allowed.
	/// </exception>
	public static Task<string> SignAsync(
		Stream message,
		ISshSigner signer,
		string signatureNamespace,
		HashAlgorithmName? hashAlgorithm = null,
		string? algorithm = null,
		CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <summary>Verifies the signature file of data.</summary>
	/// <param name="message">The data, read to its end.</param>
	/// <param name="signatureFile">
	/// The text of the file, with LF or CR LF line ends. What follows the footer is not read.
	/// </param>
	/// <param name="options">What is expected and trusted.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>A <see cref="Task{TResult}"/> that returns what was verified.</returns>
	/// <exception cref="SshSignatureFileException">Thrown when the signature is not accepted.</exception>
	public static Task<SshSignatureFileInfo> VerifyAsync(
		Stream message,
		string signatureFile,
		SshSignatureFileVerificationOptions options,
		CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();
}
