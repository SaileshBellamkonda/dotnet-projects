// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic;

/// <summary>
/// Registers the JSON Logic engine and custom operators with dependency injection.
/// </summary>
/// <remarks>
/// <para>
/// Everything is registered as a singleton. The engine is registered once and collects the custom operators of all
/// registrations; a duplicate or built-in name fails when the engine is built.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// services.AddJsonLogicOperator&lt;DaysBetweenOperator&gt;();
/// IJsonLogicEngine engine = provider.GetRequiredService&lt;IJsonLogicEngine&gt;();
/// </code>
/// </example>
public static class JsonLogicServiceCollectionExtensions
{
	/// <summary>
	/// Registers <see cref="IJsonLogicEngine"/> unless one is registered already.
	/// </summary>
	/// <param name="services">The service collection.</param>
	/// <param name="options">The engine options, or <see langword="null"/> for the defaults. The first options registered win.</param>
	/// <returns><paramref name="services"/>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is <see langword="null"/>.</exception>
	public static IServiceCollection AddJsonLogic(this IServiceCollection services, JsonLogicEngineOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(services);
		if (options is not null)
		{
			services.TryAddSingleton(options);
		}

		return AddEngine(services);
	}

	/// <summary>
	/// Registers a custom operator type, which is constructed by the container, and the engine.
	/// </summary>
	/// <typeparam name="TOperator">The operator type. It is registered once however often this is called.</typeparam>
	/// <param name="services">The service collection.</param>
	/// <returns><paramref name="services"/>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is <see langword="null"/>.</exception>
	public static IServiceCollection AddJsonLogicOperator<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TOperator>(
		this IServiceCollection services)
		where TOperator : class, IJsonLogicOperator
	{
		ArgumentNullException.ThrowIfNull(services);
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IJsonLogicOperator, TOperator>());
		return AddEngine(services);
	}

	/// <summary>
	/// Registers a custom operator instance and the engine.
	/// </summary>
	/// <param name="services">The service collection.</param>
	/// <param name="instance">The operator.</param>
	/// <returns><paramref name="services"/>.</returns>
	/// <exception cref="ArgumentNullException">
	/// Thrown when <paramref name="services"/> or <paramref name="instance"/> is <see langword="null"/>.
	/// </exception>
	public static IServiceCollection AddJsonLogicOperator(this IServiceCollection services, IJsonLogicOperator instance)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(instance);
		services.AddSingleton(instance);
		return AddEngine(services);
	}

	// The options are looked up when the engine is built, so options registered after an operator still apply.
	private static IServiceCollection AddEngine(IServiceCollection services)
	{
		services.TryAddSingleton<IJsonLogicEngine>(provider
			=> new JsonLogicEngine(provider.GetServices<IJsonLogicOperator>(), provider.GetService<JsonLogicEngineOptions>()));
		return services;
	}
}
