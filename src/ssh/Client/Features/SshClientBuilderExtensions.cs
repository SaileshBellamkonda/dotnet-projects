// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Authentication;

namespace GoldBull.Ssh.Client.Features;

/// <summary>
/// The verbs of host key checking and authentication that only a client has.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshClientBuilderExtensions
{
	/// <summary>Adds an authentication method.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="method">What is added; the key is its name.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshClientBuilder AddAuthenticationMethod(this ISshClientBuilder builder, string owner, ISshClientAuthenticationMethod method) => throw new NotImplementedException();

	/// <summary>Adds an authentication method that needs services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key it is added under.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshClientBuilder AddAuthenticationMethod(this ISshClientBuilder builder, string owner, string name, Func<IServiceProvider, ISshClientAuthenticationMethod> factory) => throw new NotImplementedException();

	/// <summary>Removes an authentication method.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="name">The key it was added under.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshClientBuilder RemoveAuthenticationMethod(this ISshClientBuilder builder, string owner, string name) => throw new NotImplementedException();

	/// <summary>Selects what decides about unknown host keys.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="policy">What is selected.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshClientBuilder UseUnknownHostKeyPolicy(this ISshClientBuilder builder, string owner, ISshUnknownHostKeyPolicy policy) => throw new NotImplementedException();

	/// <summary>Selects what decides about unknown host keys, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshClientBuilder UseUnknownHostKeyPolicy(this ISshClientBuilder builder, string owner, string name, Func<IServiceProvider, ISshUnknownHostKeyPolicy> factory) => throw new NotImplementedException();

	/// <summary>Selects what receives banners.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="handler">What is selected.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshClientBuilder UseBannerHandler(this ISshClientBuilder builder, string owner, ISshBannerHandler handler) => throw new NotImplementedException();

	/// <summary>Selects what receives banners, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshClientBuilder UseBannerHandler(this ISshClientBuilder builder, string owner, string name, Func<IServiceProvider, ISshBannerHandler> factory) => throw new NotImplementedException();

	/// <summary>Changes the settings of host key checking and authentication.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that changes it.</param>
	/// <param name="update">Changes the settings.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshClientBuilder UpdateAuthenticationOptions(this ISshClientBuilder builder, string owner, Action<SshClientAuthenticationOptions> update) => throw new NotImplementedException();
}
