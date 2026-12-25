// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Features;
using GoldBull.Ssh.Protocol.Features;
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
	public static ISshServerBuilder AddAuthenticationMethod(this ISshServerBuilder builder, string owner, ISshServerAuthenticationMethod method)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return AddMethod(builder, owner, method);
	}

	/// <summary>Adds an authentication method that needs services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key it is added under.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder AddAuthenticationMethod(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshServerAuthenticationMethod> factory)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.AddFactory(builder, owner, SshServerFeatureSeams.AUTHENTICATION_METHOD, name, factory);
	}

	/// <summary>Removes an authentication method.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="name">The key it was added under.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder RemoveAuthenticationMethod(this ISshServerBuilder builder, string owner, string name)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.Remove(builder, owner, SshServerFeatureSeams.AUTHENTICATION_METHOD, name);
	}

	/// <summary>Selects what says which methods a user needs.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="policy">What is selected.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseAuthenticationPolicy(this ISshServerBuilder builder, string owner, ISshAuthenticationPolicy policy)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.Use(builder, owner, SshServerFeatureSeams.AUTHENTICATION_POLICY, policy);
	}

	/// <summary>Selects what says which methods a user needs, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseAuthenticationPolicy(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshAuthenticationPolicy> factory)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.UseFactory(builder, owner, SshServerFeatureSeams.AUTHENTICATION_POLICY, name, factory);
	}

	/// <summary>Selects what says which keys may be used.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="verifier">What is selected.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UsePublicKeyVerifier(this ISshServerBuilder builder, string owner, ISshPublicKeyVerifier verifier)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.Use(builder, owner, SshServerFeatureSeams.PUBLIC_KEY_VERIFIER, verifier);
	}

	/// <summary>Selects what says which keys may be used, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UsePublicKeyVerifier(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshPublicKeyVerifier> factory)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.UseFactory(builder, owner, SshServerFeatureSeams.PUBLIC_KEY_VERIFIER, name, factory);
	}

	/// <summary>Selects what checks passwords.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="verifier">What is selected.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UsePasswordVerifier(this ISshServerBuilder builder, string owner, ISshPasswordVerifier verifier)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.Use(builder, owner, SshServerFeatureSeams.PASSWORD_VERIFIER, verifier);
	}

	/// <summary>Selects what checks passwords, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UsePasswordVerifier(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshPasswordVerifier> factory)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.UseFactory(builder, owner, SshServerFeatureSeams.PASSWORD_VERIFIER, name, factory);
	}

	/// <summary>Selects what admits client hosts.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="verifier">What is selected.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseHostBasedVerifier(this ISshServerBuilder builder, string owner, ISshHostBasedVerifier verifier)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.Use(builder, owner, SshServerFeatureSeams.HOST_BASED_VERIFIER, verifier);
	}

	/// <summary>Selects what admits client hosts, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseHostBasedVerifier(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshHostBasedVerifier> factory)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.UseFactory(builder, owner, SshServerFeatureSeams.HOST_BASED_VERIFIER, name, factory);
	}

	/// <summary>Selects what holds keyboard-interactive conversations.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="authenticator">What is selected.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseInteractiveAuthenticator(this ISshServerBuilder builder, string owner, ISshInteractiveAuthenticator authenticator)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.Use(builder, owner, SshServerFeatureSeams.INTERACTIVE_AUTHENTICATOR, authenticator);
	}

	/// <summary>Selects what holds keyboard-interactive conversations, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseInteractiveAuthenticator(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshInteractiveAuthenticator> factory)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.UseFactory(builder, owner, SshServerFeatureSeams.INTERACTIVE_AUTHENTICATOR, name, factory);
	}

	/// <summary>Changes the settings of authentication.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that changes it.</param>
	/// <param name="update">Changes the settings.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UpdateServerOptions(this ISshServerBuilder builder, string owner, Action<SshServerOptions> update)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.Update(builder, owner, SshServerFeatureSeams.SERVER_OPTIONS, update);
	}

	private static ISshServerBuilder AddMethod(ISshServerBuilder builder, string owner, ISshServerAuthenticationMethod method)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);
		ArgumentNullException.ThrowIfNull(method);

		if (SshServerVerbs.IsMethodName(method.Name))
		{
			return SshServerVerbs.Add(builder, owner, SshServerFeatureSeams.AUTHENTICATION_METHOD, method.Name, method);
		}

		return builder.RecordFinding(
			SshServerFeatureSeams.AUTHENTICATION_METHOD,
			string.IsNullOrWhiteSpace(method.Name) ? "(blank)" : method.Name,
			SshFeatureSeverity.Problem,
			"The name is not a method name: 1 to 64 printable US-ASCII characters without space or comma, with at most one '@' between two parts, and not \"none\".",
			owner);
	}
}
