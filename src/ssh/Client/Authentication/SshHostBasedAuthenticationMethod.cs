// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>
/// The <c>hostbased</c> method of a client: the key of the client's host vouches for a local user.
/// </summary>
/// <remarks>
/// <para>
/// The signer holds the host key and no private key is read. A key file is loaded with
/// <see cref="LoadHostKeyAsync"/>, which refuses one that ordinary users can read.
/// </para>
/// <para>
/// Specification: RFC 4252 section 9.
/// </para>
/// </remarks>
public sealed class SshHostBasedAuthenticationMethod : ISshClientAuthenticationMethod
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SshHostBasedAuthenticationMethod"/> class.
	/// </summary>
	/// <param name="hostKey">The key of the client's host. The caller keeps owning it.</param>
	/// <param name="clientHostName">The fully qualified name of the client's host.</param>
	/// <param name="clientUserName">The user on the client's host.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="hostKey"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when a name is <see langword="null"/> or blank.</exception>
	public SshHostBasedAuthenticationMethod(ISshSigner hostKey, string clientHostName, string clientUserName) => throw new NotImplementedException();

	/// <inheritdoc/>
	public string Name => "hostbased";

	/// <inheritdoc/>
	public SshTransportProtections RequiredProtection { get; }

	/// <inheritdoc/>
	public IReadOnlyList<SshMessageDeclaration> Messages { get; } = [];

	/// <summary>Reads the private key of a host from a file that only its owner and administrators can read.</summary>
	/// <param name="path">The key file.</param>
	/// <param name="registry">The key types that can be read.</param>
	/// <param name="passphrase">The passphrase of an encrypted file; empty for none.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the key, which the caller owns and disposes.</returns>
	/// <exception cref="SshKeyException">
	/// Thrown when other users can read the file, or it cannot be read as a key. It names the file and no content.
	/// </exception>
	public static ValueTask<ISshPrivateKey> LoadHostKeyAsync(string path, ISshRegistry registry, ReadOnlyMemory<char> passphrase = default, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask AuthenticateAsync(ISshClientAuthenticationContext context, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
