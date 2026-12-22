// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Authentication;

namespace GoldBull.Ssh.Server.Features;

/// <summary>
/// The verbs of authentication that only a server has.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshServerBuilderExtensions
{
	/// <summary>Adds an authentication method.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="method">What is added; the key is its name.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder AddAuthenticationMethod(this ISshServerBuilder builder, string owner, ISshServerAuthenticationMethod method) => throw new NotImplementedException();

	/// <summary>Adds an authentication method that needs services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key it is added under.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder AddAuthenticationMethod(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshServerAuthenticationMethod> factory) => throw new NotImplementedException();

	/// <summary>Removes an authentication method.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="name">The key it was added under.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder RemoveAuthenticationMethod(this ISshServerBuilder builder, string owner, string name) => throw new NotImplementedException();

	/// <summary>Selects what says which methods a user needs.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="policy">What is selected.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseAuthenticationPolicy(this ISshServerBuilder builder, string owner, ISshAuthenticationPolicy policy) => throw new NotImplementedException();

	/// <summary>Selects what says which methods a user needs, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseAuthenticationPolicy(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshAuthenticationPolicy> factory) => throw new NotImplementedException();

	/// <summary>Selects what says which keys may be used.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="verifier">What is selected.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UsePublicKeyVerifier(this ISshServerBuilder builder, string owner, ISshPublicKeyVerifier verifier) => throw new NotImplementedException();

	/// <summary>Selects what says which keys may be used, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UsePublicKeyVerifier(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshPublicKeyVerifier> factory) => throw new NotImplementedException();

	/// <summary>Selects what checks passwords.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="verifier">What is selected.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UsePasswordVerifier(this ISshServerBuilder builder, string owner, ISshPasswordVerifier verifier) => throw new NotImplementedException();

	/// <summary>Selects what checks passwords, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UsePasswordVerifier(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshPasswordVerifier> factory) => throw new NotImplementedException();

	/// <summary>Selects what admits client hosts.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="verifier">What is selected.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseHostBasedVerifier(this ISshServerBuilder builder, string owner, ISshHostBasedVerifier verifier) => throw new NotImplementedException();

	/// <summary>Selects what admits client hosts, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseHostBasedVerifier(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshHostBasedVerifier> factory) => throw new NotImplementedException();

	/// <summary>Selects what holds keyboard-interactive conversations.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="authenticator">What is selected.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseInteractiveAuthenticator(this ISshServerBuilder builder, string owner, ISshInteractiveAuthenticator authenticator) => throw new NotImplementedException();

	/// <summary>Selects what holds keyboard-interactive conversations, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseInteractiveAuthenticator(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshInteractiveAuthenticator> factory) => throw new NotImplementedException();

	/// <summary>Changes the settings of authentication.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that changes it.</param>
	/// <param name="update">Changes the settings.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UpdateServerOptions(this ISshServerBuilder builder, string owner, Action<SshServerOptions> update) => throw new NotImplementedException();
}
