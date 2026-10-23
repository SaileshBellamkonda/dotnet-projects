// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>
/// Reads back what the session protocol verbs registered in a service collection and reported to the feature catalog, so that the tests of the protocol packages and of the core verbs ask the same questions the same way.
/// </summary>
/// <remarks>
/// The methods only read: they build a provider of their own when they are given a collection, and they change nothing in what they are given.
/// </remarks>
public static class ProtocolRegistrations
{
	/// <summary>Lists the names of the transport factories that a container holds for a credential domain, in registration order.</summary>
	/// <param name="provider">The container.</param>
	/// <param name="domain">The service key of the credential domain, or <see langword="null"/> for the default domain.</param>
	/// <returns>The names of the factories registered for the domain.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="provider"/> is <see langword="null"/>.</exception>
	public static string[] FactoryNames(IServiceProvider provider, string? domain)
	{
		ArgumentNullException.ThrowIfNull(provider);

		return [.. (domain is null ? provider.GetServices<IDeviceTransportFactory>() : provider.GetKeyedServices<IDeviceTransportFactory>(domain)).Select(static factory => factory.Name)];
	}

	/// <summary>Lists the names of the transport factories that a service collection yields for a credential domain, in registration order.</summary>
	/// <param name="services">The service collection; a provider is built from it and disposed again.</param>
	/// <param name="domain">The service key of the credential domain, or <see langword="null"/> for the default domain.</param>
	/// <returns>The names of the factories registered for the domain.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	public static string[] FactoryNamesOf(IServiceCollection services, string? domain)
	{
		ArgumentNullException.ThrowIfNull(services);

		using ServiceProvider provider = services.BuildServiceProvider();
		return FactoryNames(provider, domain);
	}

	/// <summary>Lists the facilities for which a service collection holds a capability provider.</summary>
	/// <param name="services">The service collection.</param>
	/// <returns>The facility type of every <c>IDeviceCapabilityProvider&lt;T&gt;</c> registration, each once.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	public static IEnumerable<Type> CapabilityTypesRegistered(IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		return services
			.Select(static descriptor => descriptor.ServiceType)
			.Where(static type => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IDeviceCapabilityProvider<>))
			.Select(static type => type.GenericTypeArguments[0])
			.Distinct();
	}

	/// <summary>Tells whether two registrations ask the container for the same thing in the same way.</summary>
	/// <param name="first">The first registration.</param>
	/// <param name="second">The second registration.</param>
	/// <returns><see langword="true"/> when the service type and the lifetime are equal and both name the same implementation type, the same instance or the same factory.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="first"/> or <paramref name="second"/> is <see langword="null"/>.</exception>
	public static bool IsTheSameRegistration(ServiceDescriptor first, ServiceDescriptor second)
	{
		ArgumentNullException.ThrowIfNull(first);
		ArgumentNullException.ThrowIfNull(second);

		return first.ServiceType == second.ServiceType
			&& first.Lifetime == second.Lifetime
			&& ((first.ImplementationType is { } type && type == second.ImplementationType)
				|| (first.ImplementationInstance is { } instance && ReferenceEquals(instance, second.ImplementationInstance))
				|| (first.ImplementationFactory is { } factory && factory.Equals(second.ImplementationFactory)));
	}

	/// <summary>Lists the findings that the feature catalog of a container holds for the session protocol seam.</summary>
	/// <param name="provider">The container.</param>
	/// <returns>The findings on <see cref="FeatureSeams.SESSION_PROTOCOL"/>, in the order the catalog holds them.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="provider"/> is <see langword="null"/>.</exception>
	public static IReadOnlyList<FeatureFinding> ProtocolFindings(IServiceProvider provider)
	{
		ArgumentNullException.ThrowIfNull(provider);

		return [.. provider.GetRequiredService<FeatureCatalog>().Findings.Where(static finding => string.Equals(finding.Seam, FeatureSeams.SESSION_PROTOCOL, StringComparison.Ordinal))];
	}
}
