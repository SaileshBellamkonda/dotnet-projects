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
	public static ISshAuthenticationBuilder UseHostKeyVerifier(this ISshAuthenticationBuilder scope, string owner, ISshHostKeyVerifier verifier)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.Use(scope, owner, SshFeatureSeams.HOST_KEY_VERIFIER, verifier);

		return scope;
	}

	/// <summary>Selects the signer of the client's key.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="signer">The signer.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshAuthenticationBuilder UseSigner(this ISshAuthenticationBuilder scope, string owner, ISshSigner signer)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.Use(scope, owner, SshFeatureSeams.SIGNER, signer);

		return scope;
	}

	/// <summary>Selects a host key verifier that needs services of the host.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes the item from the services of the host.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshAuthenticationBuilder UseHostKeyVerifier(this ISshAuthenticationBuilder scope, string owner, string name, Func<IServiceProvider, ISshHostKeyVerifier> factory)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.UseFactory(scope, owner, SshFeatureSeams.HOST_KEY_VERIFIER, name, factory);

		return scope;
	}

	/// <summary>Selects a signer that needs services of the host.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes the item from the services of the host.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshAuthenticationBuilder UseSigner(this ISshAuthenticationBuilder scope, string owner, string name, Func<IServiceProvider, ISshSigner> factory)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.UseFactory(scope, owner, SshFeatureSeams.SIGNER, name, factory);

		return scope;
	}

	/// <summary>Selects the store of the host keys the client trusts.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="store">The store.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshAuthenticationBuilder UseKnownHostStore(this ISshAuthenticationBuilder scope, string owner, ISshKnownHostStore store)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.Use(scope, owner, SshFeatureSeams.KNOWN_HOST_STORE, store);

		return scope;
	}

	/// <summary>Selects the store of the host keys the client trusts, made with services of the host.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes the item from the services of the host.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshAuthenticationBuilder UseKnownHostStore(this ISshAuthenticationBuilder scope, string owner, string name, Func<IServiceProvider, ISshKnownHostStore> factory)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.UseFactory(scope, owner, SshFeatureSeams.KNOWN_HOST_STORE, name, factory);

		return scope;
	}

	/// <summary>Selects the store of the keys users may authenticate with.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="store">The store.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshAuthenticationBuilder UseAuthorizedKeyStore(this ISshAuthenticationBuilder scope, string owner, ISshAuthorizedKeyStore store)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.Use(scope, owner, SshFeatureSeams.AUTHORIZED_KEY_STORE, store);

		return scope;
	}

	/// <summary>Selects the store of the keys users may authenticate with, made with services of the host.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes the item from the services of the host.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshAuthenticationBuilder UseAuthorizedKeyStore(this ISshAuthenticationBuilder scope, string owner, string name, Func<IServiceProvider, ISshAuthorizedKeyStore> factory)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.UseFactory(scope, owner, SshFeatureSeams.AUTHORIZED_KEY_STORE, name, factory);

		return scope;
	}

	/// <summary>Selects what gives passphrases and PINs.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="provider">The provider.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshAuthenticationBuilder UseSecretProvider(this ISshAuthenticationBuilder scope, string owner, ISshSecretProvider provider)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.Use(scope, owner, SshFeatureSeams.SECRET_PROVIDER, provider);

		return scope;
	}

	/// <summary>Selects what gives passphrases and PINs, made with services of the host.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes the item from the services of the host.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshAuthenticationBuilder UseSecretProvider(this ISshAuthenticationBuilder scope, string owner, string name, Func<IServiceProvider, ISshSecretProvider> factory)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.UseFactory(scope, owner, SshFeatureSeams.SECRET_PROVIDER, name, factory);

		return scope;
	}
}
