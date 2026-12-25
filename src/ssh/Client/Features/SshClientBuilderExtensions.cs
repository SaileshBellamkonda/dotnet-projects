// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Audit;
using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Protocol.Features;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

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
	public static ISshClientBuilder AddAuthenticationMethod(this ISshClientBuilder builder, string owner, ISshClientAuthenticationMethod method)
	{
		Check(builder, owner);
		ArgumentNullException.ThrowIfNull(method);

		if (SshFeatureOperations.Add(builder, owner, SshFeatureSeams.AUTHENTICATION_METHOD, method.Name, SshFeatureScope.Builder, method))
		{
			SshClientMethodKey key = new(builder.Name, method.Name);
			SshClientSetup.For(builder.Services).AddMethod(builder.Services, key, ServiceDescriptor.KeyedSingleton(key, method));
		}

		return builder;
	}

	/// <summary>Adds an authentication method that needs services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key it is added under.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshClientBuilder AddAuthenticationMethod(this ISshClientBuilder builder, string owner, string name, Func<IServiceProvider, ISshClientAuthenticationMethod> factory)
	{
		Check(builder, owner);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(factory);

		if (SshFeatureOperations.Add(builder, owner, SshFeatureSeams.AUTHENTICATION_METHOD, name, SshFeatureScope.Builder, factory))
		{
			SshClientMethodKey key = new(builder.Name, name);
			SshClientSetup.For(builder.Services).AddMethod(
				builder.Services,
				key,
				ServiceDescriptor.KeyedSingleton<ISshClientAuthenticationMethod>(key, (provider, _) => factory(provider)));
		}

		return builder;
	}

	/// <summary>Removes an authentication method.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="name">The key it was added under.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshClientBuilder RemoveAuthenticationMethod(this ISshClientBuilder builder, string owner, string name)
	{
		Check(builder, owner);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		if (SshFeatureOperations.Remove(builder, owner, SshFeatureSeams.AUTHENTICATION_METHOD, name, SshFeatureScope.Builder))
		{
			SshClientSetup.For(builder.Services).RemoveMethod(builder.Services, new SshClientMethodKey(builder.Name, name));
		}

		return builder;
	}

	/// <summary>Selects what decides about unknown host keys.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="policy">What is selected.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshClientBuilder UseUnknownHostKeyPolicy(this ISshClientBuilder builder, string owner, ISshUnknownHostKeyPolicy policy)
	{
		Check(builder, owner);
		ArgumentNullException.ThrowIfNull(policy);

		return Select<ISshUnknownHostKeyPolicy>(builder, owner, SshClientFeatureSeams.UNKNOWN_HOST_KEY_POLICY, KeyOf(policy), _ => policy);
	}

	/// <summary>Selects what decides about unknown host keys, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshClientBuilder UseUnknownHostKeyPolicy(this ISshClientBuilder builder, string owner, string name, Func<IServiceProvider, ISshUnknownHostKeyPolicy> factory)
	{
		Check(builder, owner);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(factory);

		return Select(builder, owner, SshClientFeatureSeams.UNKNOWN_HOST_KEY_POLICY, name, factory);
	}

	/// <summary>Selects what receives banners.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="handler">What is selected.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshClientBuilder UseBannerHandler(this ISshClientBuilder builder, string owner, ISshBannerHandler handler)
	{
		Check(builder, owner);
		ArgumentNullException.ThrowIfNull(handler);

		return Select<ISshBannerHandler>(builder, owner, SshClientFeatureSeams.BANNER_HANDLER, KeyOf(handler), _ => handler);
	}

	/// <summary>Selects what receives banners, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshClientBuilder UseBannerHandler(this ISshClientBuilder builder, string owner, string name, Func<IServiceProvider, ISshBannerHandler> factory)
	{
		Check(builder, owner);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(factory);

		return Select(builder, owner, SshClientFeatureSeams.BANNER_HANDLER, name, factory);
	}

	/// <summary>Selects what masks the secrets of a command line before it is stored.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="redactor">The redactor; see <see cref="ISshCommandRedactor"/> for where it is applied.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshClientBuilder UseCommandRedactor(this ISshClientBuilder builder, string owner, ISshCommandRedactor redactor)
	{
		Check(builder, owner);
		ArgumentNullException.ThrowIfNull(redactor);

		return Select<ISshCommandRedactor>(builder, owner, SshClientFeatureSeams.COMMAND_REDACTOR, KeyOf(redactor), _ => redactor);
	}

	/// <summary>Selects what masks the secrets of a command line, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshClientBuilder UseCommandRedactor(this ISshClientBuilder builder, string owner, string name, Func<IServiceProvider, ISshCommandRedactor> factory)
	{
		Check(builder, owner);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(factory);

		return Select(builder, owner, SshClientFeatureSeams.COMMAND_REDACTOR, name, factory);
	}

	/// <summary>Changes the settings of host key checking and authentication.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that changes it.</param>
	/// <param name="update">Changes the settings.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshClientBuilder UpdateAuthenticationOptions(this ISshClientBuilder builder, string owner, Action<SshClientAuthenticationOptions> update)
	{
		Check(builder, owner);
		ArgumentNullException.ThrowIfNull(update);

		if (SshFeatureOperations.Update(
			builder,
			owner,
			SshClientFeatureSeams.AUTHENTICATION_OPTIONS,
			SshClientServiceCollectionExtensions.OPTIONS_KEY,
			SshFeatureScope.Builder))
		{
			builder.Services.Configure(builder.Name ?? Options.DefaultName, update);
		}

		return builder;
	}

	internal static void Check(ISshClientBuilder builder, string owner)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);
	}

	internal static string KeyOf(object item) => item.GetType().FullName ?? item.GetType().Name;

	// One selection for each client: the one before is taken out of the services.
	internal static ISshClientBuilder Select<T>(
		ISshClientBuilder builder,
		string owner,
		string seam,
		string key,
		Func<IServiceProvider, T> factory)
		where T : class
	{
		SshFeatureOperations.Select(builder, owner, seam, key, SshFeatureScope.Builder);

		foreach (ServiceDescriptor before in builder.Services
			.Where(service => service.ServiceType == typeof(T)
				&& (builder.Name is null ? !service.IsKeyedService : service.IsKeyedService && Equals(service.ServiceKey, builder.Name)))
			.ToArray())
		{
			builder.Services.Remove(before);
		}

		builder.Services.Add(builder.Name is null
			? ServiceDescriptor.Singleton(factory)
			: ServiceDescriptor.KeyedSingleton<T>(builder.Name, (provider, _) => factory(provider)));

		return builder;
	}
}
