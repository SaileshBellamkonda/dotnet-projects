// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Algorithms;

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
/// A signature is accepted only for the namespace the caller expects and only from a key the caller trusts, which is the
/// key it is verified with: the one inside the file says which of them to use and nothing more. A file that holds
/// anything that is not understood is refused.
/// </para>
/// <para>
/// Specification: draft-ietf-sshm-sshsig-format-00 sections 3, 4, 5 and 7.
/// </para>
/// </remarks>
public static class SshSignatureFile
{
	private const int BUFFER_SIZE = 64 * 1024;

	// RSA with SHA-1: ssh-rsa, and its X.509 form (RFC 6187 section 3.1).
	// Gap EXP-G46.
	private static readonly FrozenSet<string> _refused = FrozenSet.Create(StringComparer.Ordinal, "ssh-rsa", "x509v3-ssh-rsa");

	private static readonly UTF8Encoding _utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	// What verifies when the caller names no registry.
	private static readonly ImmutableArray<ISshPublicKeyAlgorithm> _builtIn =
	[
		SshEcdsaAlgorithm.NistP256,
		SshEcdsaAlgorithm.NistP384,
		SshEcdsaAlgorithm.NistP521,
		SshRsaAlgorithm.Sha256,
		SshRsaAlgorithm.Sha512,
	];
	/// <summary>Signs data.</summary>
	/// <param name="message">The data, read to its end.</param>
	/// <param name="signer">The signer.</param>
	/// <param name="signatureNamespace">What the signature is for, which a verifier has to expect.</param>
	/// <param name="hashAlgorithm">
	/// <see cref="HashAlgorithmName.SHA256"/> or <see cref="HashAlgorithmName.SHA512"/>, or <see langword="null"/> for
	/// SHA-512.
	/// </param>
	/// <param name="algorithm">
	/// One of the algorithms of the signer, or <see langword="null"/> for the first of them that may sign a file. An RSA
	/// key signs with <c>rsa-sha2-256</c> or <c>rsa-sha2-512</c>, never <c>ssh-rsa</c>, which hashes with SHA-1, nor its
	/// X.509 form <c>x509v3-ssh-rsa</c>.
	/// </param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the signature file.</returns>
	/// <exception cref="ArgumentException">
	/// Thrown when the namespace is empty or a hash or signature algorithm is not allowed.
	/// </exception>
	/// <exception cref="SshSignatureFileException">
	/// Thrown when the signer answers with another algorithm than it was asked for. A certificate signer does, so no
	/// signature file is made with a certificate.
	/// </exception>
	public static async Task<string> SignAsync(
		Stream message,
		ISshSigner signer,
		string signatureNamespace,
		HashAlgorithmName? hashAlgorithm = null,
		string? algorithm = null,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(message);
		ArgumentNullException.ThrowIfNull(signer);
		byte[] named = Encoded(signatureNamespace, nameof(signatureNamespace));
		HashAlgorithmName hash = hashAlgorithm ?? HashAlgorithmName.SHA512;
		string hashName = hash == HashAlgorithmName.SHA512 ? "sha512"
			: hash == HashAlgorithmName.SHA256 ? "sha256"
			: throw new ArgumentException("A signature file takes SHA-256 or SHA-512.", nameof(hashAlgorithm));
		string chosen = algorithm
			?? signer.Algorithms.FirstOrDefault(static name => !_refused.Contains(name))
			?? throw new ArgumentException("The signer has no algorithm that may sign a file.", nameof(signer));

		if (_refused.Contains(chosen) || !signer.Algorithms.Contains(chosen, StringComparer.Ordinal))
		{
			throw new ArgumentException($"The algorithm '{chosen}' may not sign a file, or the signer does not have it.", nameof(algorithm));
		}

		byte[] publicKey = signer.PublicKey.Blob.ToArray();
		byte[] digest = await HashAsync(message, hash, cancellationToken).ConfigureAwait(false);
		ReadOnlyMemory<byte> signature = await signer
			.SignAsync(chosen, SshSignatureBlob.SignedData(named, [], hashName, digest), cancellationToken)
			.ConfigureAwait(false);

		// An agent or a token may answer with what it likes, an SHA-1 signature among it.
		return SshSignatureBlob.AlgorithmOf(signature.Span) == chosen
			? SshSignatureArmor.Write(new SshSignatureBlob(publicKey, named, hashName, [], signature.ToArray()).Write())
			: throw Refused(SshSignatureFileFailure.AlgorithmNotAccepted, "The signer answered with another algorithm than it was asked for.");
	}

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
	/// <exception cref="ArgumentException">Thrown when the expected namespace is empty or is no text.</exception>
	public static async Task<SshSignatureFileInfo> VerifyAsync(
		Stream message,
		string signatureFile,
		SshSignatureFileVerificationOptions options,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(message);
		ArgumentNullException.ThrowIfNull(signatureFile);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(options.TrustedKeys, nameof(options));
		ArgumentNullException.ThrowIfNull(options.Algorithms, nameof(options));
		byte[] expected = Encoded(options.Namespace, nameof(options));

		// Everything the file says is judged before the data is read, which may be large.
		SshSignatureBlob blob = SshSignatureBlob.Read(SshSignatureArmor.Read(signatureFile));

		if (blob.Namespace.Length == 0)
		{
			throw Refused(SshSignatureFileFailure.Malformed, "The signature has no namespace.");
		}

		if (!blob.Namespace.AsSpan().SequenceEqual(expected))
		{
			throw Refused(SshSignatureFileFailure.NamespaceMismatch, "The signature is for another namespace.");
		}

		HashAlgorithmName hash = blob.Hash switch
		{
			"sha512" => HashAlgorithmName.SHA512,
			"sha256" => HashAlgorithmName.SHA256,
			_ => throw Refused(SshSignatureFileFailure.AlgorithmNotAccepted, "The hash of the signature is not accepted."),
		};
		string name = SshSignatureBlob.AlgorithmOf(blob.Signature);

		if (_refused.Contains(name) || !options.Algorithms.Contains(name, StringComparer.Ordinal))
		{
			throw Refused(SshSignatureFileFailure.AlgorithmNotAccepted, "The signature algorithm is not accepted.");
		}

		SshPublicKey trusted = options.TrustedKeys.FirstOrDefault(key => key.Blob.Span.SequenceEqual(blob.PublicKey))
			?? throw Refused(SshSignatureFileFailure.UntrustedKey, "The key that signed is not trusted.");
		ISshPublicKeyAlgorithm? algorithm = Find(options.Registry, name);

		if (algorithm is null || algorithm.KeyType != trusted.KeyType)
		{
			throw Refused(SshSignatureFileFailure.AlgorithmNotAccepted, "No accepted algorithm verifies a key of this type.");
		}

		byte[] digest = await HashAsync(message, hash, cancellationToken).ConfigureAwait(false);

		return algorithm.Verify(trusted, SshSignatureBlob.SignedData(blob.Namespace, blob.Reserved, blob.Hash, digest), blob.Signature)
			? new SshSignatureFileInfo { PublicKey = trusted, Namespace = options.Namespace, Algorithm = name, HashAlgorithm = hash }
			: throw Refused(SshSignatureFileFailure.BadSignature, "The signature does not match the data.");
	}

	private static SshSignatureFileException Refused(SshSignatureFileFailure failure, string message) => new(message) { Failure = failure };

	private static byte[] Encoded(string signatureNamespace, string parameter)
	{
		ArgumentException.ThrowIfNullOrEmpty(signatureNamespace, parameter);

		try
		{
			return _utf8.GetBytes(signatureNamespace);
		}
		catch (EncoderFallbackException exception)
		{
			throw new ArgumentException("The namespace is not text.", parameter, exception);
		}
	}

	private static ISshPublicKeyAlgorithm? Find(ISshRegistry? registry, string name) =>
		registry is null
			? _builtIn.FirstOrDefault(algorithm => algorithm.Name == name)
			: registry.PublicKeyAlgorithms.TryGet(name, out ISshPublicKeyAlgorithm? registered) ? registered : null;

	private static async Task<byte[]> HashAsync(Stream message, HashAlgorithmName hash, CancellationToken cancellationToken)
	{
		using IncrementalHash running = IncrementalHash.CreateHash(hash);
		byte[] buffer = ArrayPool<byte>.Shared.Rent(BUFFER_SIZE);

		try
		{
			int read;

			while ((read = await message.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
			{
				running.AppendData(buffer, 0, read);

				// A stream may not look at the token, and may not end either.
				cancellationToken.ThrowIfCancellationRequested();
			}

			return running.GetHashAndReset();
		}
		finally
		{
			ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
		}
	}
}
