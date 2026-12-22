// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>A public key file.</summary>
/// <remarks>Specification: RFC 4716 sections 3 and 4.</remarks>
public sealed class SshPublicKeyFile
{
	/// <summary>Gets the key.</summary>
	/// <value>The key of the body.</value>
	public required SshPublicKey Key { get; init; }

	/// <summary>Gets the comment.</summary>
	/// <value>The <c>Comment</c> header without surrounding quotes, or <see langword="null"/>.</value>
	public string? Comment { get; init; }

	/// <summary>Gets the other headers, which are kept when the file is written again.</summary>
	/// <value>Tag and value, in the order of the file.</value>
	public IReadOnlyList<KeyValuePair<string, string>> Headers { get; init; } = [];

	/// <summary>Reads a file from its text.</summary>
	/// <param name="text">The whole file, with CR, LF or CR LF line ends.</param>
	/// <param name="registry">The key types.</param>
	/// <returns>The file.</returns>
	/// <exception cref="SshKeyException">Thrown when the text is not a public key file of a known key type.</exception>
	public static SshPublicKeyFile Parse(string text, ISshRegistry registry) => throw new NotImplementedException();

	/// <summary>Reads a file from a stream, and no further than the size limit.</summary>
	/// <param name="stream">The stream.</param>
	/// <param name="registry">The key types.</param>
	/// <param name="options">The bounds; <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the file.</returns>
	/// <exception cref="SshKeyException">Thrown when the content is too large or is not a public key file.</exception>
	public static ValueTask<SshPublicKeyFile> ReadAsync(Stream stream, ISshRegistry registry, SshKeyFileOptions? options = null, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <summary>Writes the file.</summary>
	/// <returns>The text, with the line ends of the platform and no line over 72 bytes.</returns>
	public string Write() => throw new NotImplementedException();
}
