// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Defence;

namespace GoldBull.Ssh.Server.Features;

/// <summary>
/// The verbs of authorization and defence.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshServerGuardBuilderExtensions
{
	/// <summary>Adds an authorization policy.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key it is added under.</param>
	/// <param name="policy">What is added.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder AddAuthorizationPolicy(this ISshServerBuilder builder, string owner, string name, ISshAuthorizationPolicy policy)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.Add(builder, owner, SshServerFeatureSeams.AUTHORIZATION_POLICY, name, policy);
	}

	/// <summary>Adds an authorization policy that needs services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key it is added under.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder AddAuthorizationPolicy(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshAuthorizationPolicy> factory)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.AddFactory(builder, owner, SshServerFeatureSeams.AUTHORIZATION_POLICY, name, factory);
	}

	/// <summary>Removes an authorization policy.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="name">The key it was added under.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder RemoveAuthorizationPolicy(this ISshServerBuilder builder, string owner, string name)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.Remove(builder, owner, SshServerFeatureSeams.AUTHORIZATION_POLICY, name);
	}

	/// <summary>Adds an address policy.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key it is added under.</param>
	/// <param name="policy">What is added.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder AddAddressPolicy(this ISshServerBuilder builder, string owner, string name, ISshAddressPolicy policy)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.Add(builder, owner, SshServerFeatureSeams.ADDRESS_POLICY, name, policy);
	}

	/// <summary>Adds an address policy that needs services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key it is added under.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder AddAddressPolicy(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshAddressPolicy> factory)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.AddFactory(builder, owner, SshServerFeatureSeams.ADDRESS_POLICY, name, factory);
	}

	/// <summary>Removes an address policy.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="name">The key it was added under.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder RemoveAddressPolicy(this ISshServerBuilder builder, string owner, string name)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.Remove(builder, owner, SshServerFeatureSeams.ADDRESS_POLICY, name);
	}

	/// <summary>Selects what counts failed attempts.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="guard">What is selected.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseAttemptGuard(this ISshServerBuilder builder, string owner, ISshAttemptGuard guard)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.Use(builder, owner, SshServerFeatureSeams.ATTEMPT_GUARD, guard);
	}

	/// <summary>Selects what counts failed attempts, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseAttemptGuard(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshAttemptGuard> factory)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.UseFactory(builder, owner, SshServerFeatureSeams.ATTEMPT_GUARD, name, factory);
	}

	/// <summary>Changes the settings of defence.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that changes it.</param>
	/// <param name="update">Changes the settings.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UpdateDefenceOptions(this ISshServerBuilder builder, string owner, Action<SshServerDefenceOptions> update)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.Update(builder, owner, SshServerFeatureSeams.DEFENCE_OPTIONS, update);
	}
}
