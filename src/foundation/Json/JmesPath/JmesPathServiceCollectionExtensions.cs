// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.JmesPath;

/// <summary>
/// Registers the JMESPath engine and custom functions with dependency injection.
/// </summary>
/// <remarks>
/// <para>
/// Everything is registered as a singleton. The engine is registered once and collects the custom functions of all
/// registrations; a duplicate or built-in name fails when the engine is built.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// services.AddJmesPathFunction&lt;ParseHostFunction&gt;();
/// IJmesPathEngine engine = provider.GetRequiredService&lt;IJmesPathEngine&gt;();
/// </code>
/// </example>
public static class JmesPathServiceCollectionExtensions
{
	/// <summary>
	/// Registers <see cref="IJmesPathEngine"/> unless one is registered already.
	/// </summary>
	/// <param name="services">The service collection.</param>
	/// <param name="options">The engine limits, or <see langword="null"/> for the defaults. The first options registered win.</param>
	/// <returns><paramref name="services"/>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is <see langword="null"/>.</exception>
	public static IServiceCollection AddJmesPath(this IServiceCollection services, JmesPathOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(services);
		if (options is not null)
		{
			// Registered apart from the engine, so that a function registered first does not decide the limits.
			services.TryAddSingleton(options);
		}

		services.TryAddSingleton<IJmesPathEngine>(
			provider => new JmesPathEngine(provider.GetServices<IJmesPathFunction>(), provider.GetService<JmesPathOptions>()));
		return services;
	}

	/// <summary>
	/// Registers a custom function type, which is constructed by the container, and the engine.
	/// </summary>
	/// <typeparam name="TFunction">The function type. It is registered once however often this is called.</typeparam>
	/// <param name="services">The service collection.</param>
	/// <returns><paramref name="services"/>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is <see langword="null"/>.</exception>
	public static IServiceCollection AddJmesPathFunction<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TFunction>(
		this IServiceCollection services)
		where TFunction : class, IJmesPathFunction
	{
		ArgumentNullException.ThrowIfNull(services);
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IJmesPathFunction, TFunction>());
		return services.AddJmesPath();
	}

	/// <summary>
	/// Registers a custom function instance and the engine.
	/// </summary>
	/// <param name="services">The service collection.</param>
	/// <param name="instance">The function.</param>
	/// <returns><paramref name="services"/>.</returns>
	/// <exception cref="ArgumentNullException">
	/// Thrown when <paramref name="services"/> or <paramref name="instance"/> is <see langword="null"/>.
	/// </exception>
	public static IServiceCollection AddJmesPathFunction(this IServiceCollection services, IJmesPathFunction instance)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(instance);
		services.AddSingleton(instance);
		return services.AddJmesPath();
	}
}
