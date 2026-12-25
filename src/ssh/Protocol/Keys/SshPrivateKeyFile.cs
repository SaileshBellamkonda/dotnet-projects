// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;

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
	private const string PLAIN = "PRIVATE KEY";
	private const string ENCRYPTED = "ENCRYPTED PRIVATE KEY";

	// A lower count would make guessing the passphrase of a written file cheap. Files of others are read as they are.
	private const int MINIMUM_ITERATIONS = 10_000;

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
	public static ISshPrivateKey Parse(ReadOnlySpan<char> text, ISshRegistry registry, ReadOnlySpan<char> passphrase = default, SshKeyFileOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(registry);
		options ??= new SshKeyFileOptions();

		// Gap KEY-G11.
		if (text.Length > options.MaximumFileSize || Encoding.UTF8.GetByteCount(text) > options.MaximumFileSize)
		{
			throw new SshKeyException($"The file is larger than {options.MaximumFileSize} bytes.") { Failure = SshKeyFailure.LimitExceeded };
		}

		if (!PemEncoding.TryFind(text, out PemFields fields))
		{
			throw new SshKeyException("The file holds no complete PEM block.") { Failure = SshKeyFailure.Malformed };
		}

		ReadOnlySpan<char> label = text[fields.Label];
		bool encrypted = label.SequenceEqual(ENCRYPTED);

		if (!encrypted && !label.SequenceEqual(PLAIN))
		{
			throw new SshKeyException($"A '{label}' block is not a private key file that is read.") { Failure = SshKeyFailure.Unsupported };
		}

		byte[] content = new byte[fields.DecodedDataLength];
		byte[]? opened = null;

		try
		{
			if (!Convert.TryFromBase64Chars(text[fields.Base64Data], content, out int written) || written != content.Length)
			{
				throw new SshKeyException("The PEM block is damaged.") { Failure = SshKeyFailure.Malformed };
			}

			if (encrypted)
			{
				opened = SshPkcs8.Decrypt(content, passphrase, options.MaximumIterations);
			}

			return Import(opened ?? content, registry);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(content);
			CryptographicOperations.ZeroMemory(opened);
		}
	}

	/// <summary>Writes a key as the text of a file.</summary>
	/// <param name="key">The key.</param>
	/// <param name="options">The passphrase or the request for an unencrypted file.</param>
	/// <returns>The text.</returns>
	/// <remarks>
	/// <para>
	/// A passphrase, when one is given, encrypts the key, whatever <see cref="SshPrivateKeyWriteOptions.Unencrypted"/>
	/// says. The text of an unencrypted key stays in memory until it is collected.
	/// </para>
	/// </remarks>
	/// <exception cref="ArgumentException">
	/// Thrown when there is no passphrase and no request for an unencrypted file, or the iteration count is under 10000.
	/// </exception>
	public static string Write(ISshPrivateKey key, SshPrivateKeyWriteOptions options)
	{
		char[] text = Armour(key, options);
		string result = new(text);
		text.AsSpan().Clear();

		return result;
	}

	/// <summary>Writes a key to a file that only its owner can read, replacing a file that is there.</summary>
	/// <param name="path">The path of the file.</param>
	/// <param name="key">The key.</param>
	/// <param name="options">The passphrase or the request for an unencrypted file.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <remarks>
	/// The new file is flushed to disk, its folder is not. After a crash the old file, or none, can be there instead of the
	/// new one.
	/// </remarks>
	/// <returns>A <see cref="ValueTask"/> that completes when the file is written.</returns>
	/// <exception cref="ArgumentException">
	/// Thrown when there is no passphrase and no request for an unencrypted file, or the iteration count is under 10000.
	/// </exception>
	public static async ValueTask WriteFileAsync(string path, ISshPrivateKey key, SshPrivateKeyWriteOptions options, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);
		char[] text = Armour(key, options);
		byte[] content = Encoding.ASCII.GetBytes(text);
		text.AsSpan().Clear();

		try
		{
			await SshOwnerOnlyFile.ReplaceAsync(Path.GetFullPath(path), content, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(content);
		}
	}

	private static char[] Armour(ISshPrivateKey key, SshPrivateKeyWriteOptions options)
	{
		ArgumentNullException.ThrowIfNull(key);
		ArgumentNullException.ThrowIfNull(options);

		if (options.Passphrase.IsEmpty && !options.Unencrypted)
		{
			throw new ArgumentException("A passphrase or the request for an unencrypted file is needed.", nameof(options));
		}

		ArgumentOutOfRangeException.ThrowIfLessThan(options.Iterations, MINIMUM_ITERATIONS, nameof(options));
		Memory<byte> information = key.ExportPkcs8PrivateKey();

		try
		{
			bool encrypted = !options.Passphrase.IsEmpty;
			ReadOnlySpan<byte> content = encrypted
				? SshPkcs8.Encrypt(information.Span, options.Passphrase.Span, options.Iterations)
				: information.Span;
			string label = encrypted ? ENCRYPTED : PLAIN;

			// One more character for the line end that closes the file.
			char[] text = new char[PemEncoding.GetEncodedSize(label.Length, content.Length) + 1];
			PemEncoding.TryWrite(label, content, text, out _);
			text[^1] = '\n';

			return text;
		}
		finally
		{
			CryptographicOperations.ZeroMemory(information.Span);
		}
	}

	// Each key type is asked in turn; one that does not know the algorithm answers null.
	private static ISshPrivateKey Import(ReadOnlySpan<byte> information, ISshRegistry registry)
	{
		foreach (ISshKeyType type in registry.KeyTypes)
		{
			if (type.ImportPkcs8PrivateKey(information) is ISshPrivateKey key)
			{
				return key;
			}
		}

		throw new SshKeyException("No key type knows the algorithm of the private key.") { Failure = SshKeyFailure.Unsupported };
	}
}
