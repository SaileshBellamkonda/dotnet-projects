// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// The verbs of host and user authentication.
/// </summary>
/// <remarks>
/// <para>
/// Selecting again on the same builder replaces the selection, which is information.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshAuthenticationBuilderExtensions
{
	/// <summary>Selects what decides whether a server's host key is trusted. Only it is asked.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="verifier">The verifier.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshAuthenticationBuilder UseHostKeyVerifier(this ISshAuthenticationBuilder scope, string owner, ISshHostKeyVerifier verifier) => throw new NotImplementedException();

	/// <summary>Selects the signer of the client's key.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="signer">The signer.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshAuthenticationBuilder UseSigner(this ISshAuthenticationBuilder scope, string owner, ISshSigner signer) => throw new NotImplementedException();

	/// <summary>Selects a host key verifier that needs services of the host.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes the item from the services of the host.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshAuthenticationBuilder UseHostKeyVerifier(this ISshAuthenticationBuilder scope, string owner, string name, Func<IServiceProvider, ISshHostKeyVerifier> factory) => throw new NotImplementedException();

	/// <summary>Selects a signer that needs services of the host.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes the item from the services of the host.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshAuthenticationBuilder UseSigner(this ISshAuthenticationBuilder scope, string owner, string name, Func<IServiceProvider, ISshSigner> factory) => throw new NotImplementedException();
}
