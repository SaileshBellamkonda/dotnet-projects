// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Keys;

namespace GoldBull.Ssh.Extensions.Experimental.KeyFormat;

/// <summary>
/// Reads public key files of the revised RFC 4716, whose body may hold a certificate.
/// </summary>
/// <remarks>
/// <para>
/// The file format is that of <see cref="SshPublicKeyFile"/>, which also writes such a file. The body may be a
/// certificate blob as well as a public key blob; its type has to be in the registry, which the certificate package
/// puts there, and the certificate has to be well formed. Whether it is to be trusted is not judged. The bounds are
/// those of the format: lines of 72 bytes, header tags of 64 and values of 1024, and the largest file of the options.
/// Fingerprints stay SHA-256 by default.
/// </para>
/// <para>
/// Specification: draft-josefsson-ssh-rfc4716-00 section 3.4; RFC 4716 section 3.
/// </para>
/// </remarks>
public static class SshRfc4716RevisionFile
{
	/// <summary>Reads a file from its text.</summary>
	/// <param name="text">The whole file, with CR, LF or CR LF line ends.</param>
	/// <param name="registry">The key types that can be read, the certificate types included.</param>
	/// <param name="options">The bounds; <see langword="null"/> for the defaults.</param>
	/// <returns>The file.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> or <paramref name="registry"/> is <see langword="null"/>.</exception>
	/// <exception cref="SshKeyException">Thrown when the file is too large or malformed, or its type is not known.</exception>
	public static SshPublicKeyFile Parse(string text, ISshRegistry registry, SshKeyFileOptions? options = null) =>
		SshPublicKeyFile.Parse(text, registry, options);

	/// <summary>Reads a file from a stream, and no further than the size limit.</summary>
	/// <param name="stream">The stream.</param>
	/// <param name="registry">The key types that can be read, the certificate types included.</param>
	/// <param name="options">The bounds; <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the file.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="stream"/> or <paramref name="registry"/> is <see langword="null"/>.</exception>
	/// <exception cref="SshKeyException">Thrown when the content is too large or malformed, or its type is not known.</exception>
	public static ValueTask<SshPublicKeyFile> ReadAsync(Stream stream, ISshRegistry registry, SshKeyFileOptions? options = null, CancellationToken cancellationToken = default) =>
		SshPublicKeyFile.ReadAsync(stream, registry, options, cancellationToken);
}
