// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Reads what a service collection already holds of a kind of sink, hook, policy, parser or classifier, and removes it, so that a verb that is called once for each credential domain registers its sink once and a verb that removes a sink finds it by type.
/// </summary>
/// <remarks>
/// <para>
/// <c>TryAddEnumerable</c> collapses an instance by its runtime type but ignores the service key, and a plugin that creates its sink anew on every call would add one sink of the same type for each domain. A sink is therefore
/// identified by its type: a domain keeps one sink of each type, whether it was added as a type or as an instance. A registration whose type cannot be told without running it (a factory) is not taken for any type.
/// </para>
/// </remarks>
internal static class SinkRegistrations
{
	/// <summary>Gets whether a service collection already holds a sink of an implementation type for a service key.</summary>
	/// <param name="services">The service collection.</param>
	/// <param name="serviceType">The service type of the sinks: <see cref="ISessionTranscriptSink"/> or <see cref="IAuditSink"/>.</param>
	/// <param name="serviceKey">The service key of the registration, or <see langword="null"/> for a registration without a key.</param>
	/// <param name="implementation">The implementation type of the sink.</param>
	/// <returns><see langword="true"/> when a registration for the key holds an instance of the type, or names the type.</returns>
	/// <exception cref="ArgumentNullException">An argument other than <paramref name="serviceKey"/> is <see langword="null"/>.</exception>
	internal static bool Holds(IServiceCollection services, Type serviceType, string? serviceKey, Type implementation)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(serviceType);
		ArgumentNullException.ThrowIfNull(implementation);

		foreach (ServiceDescriptor descriptor in services)
		{
			if (descriptor.ServiceType != serviceType || descriptor.IsKeyedService != (serviceKey is not null))
			{
				continue;
			}

			if (serviceKey is not null && !string.Equals(descriptor.ServiceKey as string, serviceKey, StringComparison.Ordinal))
			{
				continue;
			}

			Type? held = descriptor.IsKeyedService
				? descriptor.KeyedImplementationInstance?.GetType() ?? descriptor.KeyedImplementationType
				: descriptor.ImplementationInstance?.GetType() ?? descriptor.ImplementationType;
			if (held == implementation)
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>Removes every registration of a sink, a hook or a policy of an implementation type for a service key.</summary>
	/// <param name="services">The service collection.</param>
	/// <param name="serviceType">The service type of the registrations: for example <see cref="ISessionTranscriptSink"/>, <see cref="IAuditSink"/> or <see cref="IApprovalHook"/>.</param>
	/// <param name="serviceKey">The service key of the registrations, or <see langword="null"/> for the registrations without a key.</param>
	/// <param name="implementation">The implementation type; a registration holds it when it names the type or holds an instance of exactly that type.</param>
	/// <returns><see langword="true"/> when at least one registration was removed.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <remarks>A registration whose type cannot be told without running it (a factory) is not taken for any type, as <see cref="Holds"/> does not take it.</remarks>
	internal static bool RemoveAll(IServiceCollection services, Type serviceType, string? serviceKey, Type implementation)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(serviceType);
		ArgumentNullException.ThrowIfNull(implementation);

		bool removed = false;
		for (int index = services.Count - 1; index >= 0; index--)
		{
			ServiceDescriptor descriptor = services[index];
			if (descriptor.ServiceType != serviceType || descriptor.IsKeyedService != (serviceKey is not null))
			{
				continue;
			}

			if (serviceKey is not null && !string.Equals(descriptor.ServiceKey as string, serviceKey, StringComparison.Ordinal))
			{
				continue;
			}

			Type? held = descriptor.IsKeyedService
				? descriptor.KeyedImplementationInstance?.GetType() ?? descriptor.KeyedImplementationType
				: descriptor.ImplementationInstance?.GetType() ?? descriptor.ImplementationType;
			if (held == implementation)
			{
				services.RemoveAt(index);
				removed = true;
			}
		}

		return removed;
	}
}
