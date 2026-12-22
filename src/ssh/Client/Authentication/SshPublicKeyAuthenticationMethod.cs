// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>
/// The <c>publickey</c> method of a client, over signers that hold the keys.
/// </summary>
/// <remarks>
/// <para>
/// The keys are tried in the order of the signers, one request at a time. The server is asked about a key before it is
/// signed with, and an answer that names another algorithm or key ends the connection. No private key is read: a signer
/// gets the data and the algorithm name and returns the signature.
/// </para>
/// <para>
/// An RSA key signs with the SHA-2 names the server lists in <c>server-sig-algs</c>, the SHA-512 one first, and with
/// that one when the server lists none. <c>ssh-rsa</c> is used only where the legacy algorithms are enabled.
/// </para>
/// <para>
/// Specification: RFC 4252 section 7; RFC 8308 section 3.1; RFC 8332 sections 3.2 and 3.3.
/// </para>
/// </remarks>
public sealed class SshPublicKeyAuthenticationMethod : ISshClientAuthenticationMethod
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SshPublicKeyAuthenticationMethod"/> class.
	/// </summary>
	/// <param name="signers">The keys, in the order they are tried. The caller keeps owning them.</param>
	/// <exception cref="ArgumentException">Thrown when there is no signer or one is <see langword="null"/>.</exception>
	public SshPublicKeyAuthenticationMethod(params IReadOnlyList<ISshSigner> signers) => throw new NotImplementedException();

	/// <inheritdoc/>
	public string Name => "publickey";

	/// <inheritdoc/>
	public SshTransportProtections RequiredProtection { get; }

	/// <inheritdoc/>
	public IReadOnlyList<SshMessageDeclaration> Messages { get; } = [];

	/// <inheritdoc/>
	public ValueTask AuthenticateAsync(ISshClientAuthenticationContext context, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
