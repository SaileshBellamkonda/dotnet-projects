// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Features;
using GoldBull.Ssh.Protocol.Features;
using GoldBull.Ssh.Protocol.Middleware;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Client.Features;

/// <summary>
/// The verbs of the middleware of a client.
/// </summary>
/// <remarks>
/// <para>
/// A middleware is registered under an owner and a name; its audit name, and the name a pipeline builder places it by,
/// is <c>owner/name</c>. Without a builder, middleware run in the order they are registered, and one that is removed and
/// added again moves to the end.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static partial class SshClientMiddlewareBuilderExtensions
{
	/// <summary>Adds a middleware.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The name of the middleware.</param>
	/// <param name="middleware">The middleware; one instance for every connection.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshClientBuilder AddMiddleware(this ISshClientBuilder builder, string owner, string name, ISshClientMiddleware middleware)
	{
		SshClientBuilderExtensions.Check(builder, owner);
		ArgumentNullException.ThrowIfNull(middleware);
		string key = Key(owner, name);

		if (SshFeatureOperations.Add(builder, owner, SshFeatureSeams.CLIENT_MIDDLEWARE, key, SshFeatureScope.Builder, middleware))
		{
			SshClientMiddlewareKey service = new(builder.Name, key);
			SshClientSetup.For(builder.Services).AddMiddleware(builder.Services, service, ServiceDescriptor.KeyedSingleton(service, middleware));
		}

		return builder;
	}

	/// <summary>Adds a middleware that needs services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The name of the middleware.</param>
	/// <param name="factory">Makes it, once for the container; the host does not start when it fails.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshClientBuilder AddMiddleware(this ISshClientBuilder builder, string owner, string name, Func<IServiceProvider, ISshClientMiddleware> factory)
	{
		SshClientBuilderExtensions.Check(builder, owner);
		ArgumentNullException.ThrowIfNull(factory);
		string key = Key(owner, name);

		if (SshFeatureOperations.Add(builder, owner, SshFeatureSeams.CLIENT_MIDDLEWARE, key, SshFeatureScope.Builder, factory))
		{
			SshClientMiddlewareKey service = new(builder.Name, key);
			SshClientSetup.For(builder.Services).AddMiddleware(
				builder.Services,
				service,
				ServiceDescriptor.KeyedSingleton<ISshClientMiddleware>(service, (provider, _) => factory(provider)));
		}

		return builder;
	}

	/// <summary>Removes a middleware.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The owner it was added under.</param>
	/// <param name="name">The name it was added under.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshClientBuilder RemoveMiddleware(this ISshClientBuilder builder, string owner, string name)
	{
		SshClientBuilderExtensions.Check(builder, owner);
		string key = Key(owner, name);

		if (SshFeatureOperations.Remove(builder, owner, SshFeatureSeams.CLIENT_MIDDLEWARE, key, SshFeatureScope.Builder))
		{
			SshClientSetup.For(builder.Services).RemoveMiddleware(builder.Services, new SshClientMiddlewareKey(builder.Name, key));
		}

		return builder;
	}

	/// <summary>Orders middleware with blocks of context types. Blocks of several calls append in the order of the calls.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="configure">Declares the blocks.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public static ISshClientBuilder UseMiddleware(this ISshClientBuilder builder, Action<ISshClientPipelineBuilder> configure)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);
		configure(new SshClientPipelineBuilder(builder));

		return builder;
	}

	/// <summary>Adds a context type that is not one of the stable ones, so that the start-up checks know it.</summary>
	/// <typeparam name="TContext">The context type, such as that of a library with requests of its own.</typeparam>
	/// <param name="builder">The builder.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The host does not start with a middleware that handles no context type it knows. A context type a pipeline builder
	/// declares a block for is known without this call.
	/// </remarks>
	public static ISshClientBuilder AddMiddlewareContext<TContext>(this ISshClientBuilder builder)
		where TContext : SshClientContext
	{
		ArgumentNullException.ThrowIfNull(builder);
		SshClientSetup.For(builder.Services).AddContext(
			builder.Name,
			SshMiddlewareContextType.Of<TContext>(static middleware => middleware is ISshClientMiddleware<TContext>));

		return builder;
	}

	private static string Key(string owner, string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		return owner + "/" + name;
	}
}
