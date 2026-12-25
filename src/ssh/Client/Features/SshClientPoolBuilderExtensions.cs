// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Pooling;

using GoldBull.Ssh.Protocol.Features;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Client.Features;

/// <summary>
/// The verbs of pooling, reconnecting and keepalives.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshClientPoolBuilderExtensions
{
	/// <summary>Selects what decides which connections are used again.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="policy">What is selected.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshClientBuilder UsePoolPolicy(this ISshClientBuilder builder, string owner, ISshPoolPolicy policy)
	{
		SshClientBuilderExtensions.Check(builder, owner);
		ArgumentNullException.ThrowIfNull(policy);

		return SshClientBuilderExtensions.Select<ISshPoolPolicy>(
			builder,
			owner,
			SshPoolFeatureSeams.POOL_POLICY,
			SshClientBuilderExtensions.KeyOf(policy),
			_ => policy);
	}

	/// <summary>Selects what decides which connections are used again, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshClientBuilder UsePoolPolicy(this ISshClientBuilder builder, string owner, string name, Func<IServiceProvider, ISshPoolPolicy> factory)
	{
		SshClientBuilderExtensions.Check(builder, owner);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(factory);

		return SshClientBuilderExtensions.Select(builder, owner, SshPoolFeatureSeams.POOL_POLICY, name, factory);
	}

	/// <summary>Selects what decides when a lost connection is made again.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="policy">What is selected.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshClientBuilder UseReconnectPolicy(this ISshClientBuilder builder, string owner, ISshReconnectPolicy policy)
	{
		SshClientBuilderExtensions.Check(builder, owner);
		ArgumentNullException.ThrowIfNull(policy);

		return SshClientBuilderExtensions.Select<ISshReconnectPolicy>(
			builder,
			owner,
			SshPoolFeatureSeams.RECONNECT_POLICY,
			SshClientBuilderExtensions.KeyOf(policy),
			_ => policy);
	}

	/// <summary>Selects what decides when a lost connection is made again, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshClientBuilder UseReconnectPolicy(this ISshClientBuilder builder, string owner, string name, Func<IServiceProvider, ISshReconnectPolicy> factory)
	{
		SshClientBuilderExtensions.Check(builder, owner);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(factory);

		return SshClientBuilderExtensions.Select(builder, owner, SshPoolFeatureSeams.RECONNECT_POLICY, name, factory);
	}

	/// <summary>Changes the settings of the pool.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that changes it.</param>
	/// <param name="update">Changes the settings.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshClientBuilder UpdatePoolOptions(this ISshClientBuilder builder, string owner, Action<SshPoolOptions> update)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return Update(builder, owner, SshPoolFeatureSeams.POOL_OPTIONS, SshClientServiceCollectionExtensions.POOL_OPTIONS_KEY, update);
	}

	/// <summary>Changes the settings of reconnecting.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that changes it.</param>
	/// <param name="update">Changes the settings.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshClientBuilder UpdateReconnectOptions(this ISshClientBuilder builder, string owner, Action<SshReconnectOptions> update)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return Update(builder, owner, SshPoolFeatureSeams.RECONNECT_OPTIONS, SshClientServiceCollectionExtensions.RECONNECT_OPTIONS_KEY, update);
	}

	/// <summary>Changes the settings of keepalives.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that changes it.</param>
	/// <param name="update">Changes the settings.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshClientBuilder UpdateKeepaliveOptions(this ISshClientBuilder builder, string owner, Action<SshKeepaliveOptions> update)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return Update(builder, owner, SshPoolFeatureSeams.KEEPALIVE_OPTIONS, SshClientServiceCollectionExtensions.KEEPALIVE_OPTIONS_KEY, update);
	}

	private static ISshClientBuilder Update<TOptions>(ISshClientBuilder builder, string owner, string seam, string key, Action<TOptions> update)
		where TOptions : class
	{
		SshClientBuilderExtensions.Check(builder, owner);
		ArgumentNullException.ThrowIfNull(update);

		if (SshFeatureOperations.Update(builder, owner, seam, key, SshFeatureScope.Builder))
		{
			builder.Services.Configure(builder.Name ?? Options.DefaultName, update);
		}

		return builder;
	}
}
