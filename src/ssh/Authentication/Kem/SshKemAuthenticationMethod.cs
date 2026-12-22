// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

using GoldBull.Ssh.Client.Authentication;

namespace GoldBull.Ssh.Authentication.Kem;

/// <summary>
/// Authenticates a client with decapsulation keys, by the <c>publickey-kem</c> method.
/// </summary>
/// <remarks>
/// <para>
/// A challenge is answered only when it repeats the algorithm and the key of the request and its ciphertext has the
/// length of the algorithm. To allow no other method, name this one in
/// <see cref="SshClientAuthenticationOptions.AllowedMethods"/>.
/// </para>
/// <para>
/// Specification: draft-liu-sshm-kem-userauth-00 sections 4 and 6.
/// </para>
/// </remarks>
public sealed class SshKemAuthenticationMethod : ISshClientAuthenticationMethod
{
	/// <summary>Creates the method.</summary>
	/// <param name="keys">The keys, tried in their order, which the caller owns.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="keys"/> is <see langword="null"/>.</exception>
	public SshKemAuthenticationMethod(params IReadOnlyList<ISshKemPrivateKey> keys) => throw new NotImplementedException();

	/// <inheritdoc/>
	public string Name => SshKemAlgorithmNames.METHOD;

	/// <inheritdoc/>
	public SshTransportProtections RequiredProtection => throw new NotImplementedException();

	/// <inheritdoc/>
	public IReadOnlyList<SshMessageDeclaration> Messages => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask AuthenticateAsync(ISshClientAuthenticationContext context, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();
}
