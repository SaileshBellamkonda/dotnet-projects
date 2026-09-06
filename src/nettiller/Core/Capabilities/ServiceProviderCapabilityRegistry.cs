// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Capabilities;

/// <summary>
/// The capability registry of a container: the <see cref="IDeviceCapabilityProvider{T}"/> registrations of the service provider, unkeyed, in the order they were registered.
/// </summary>
/// <remarks>
/// <para>
/// The providers are shared by every credential domain, like the protocol verbs that register them; a provider tells domains apart through the transport of the lease it is asked about. A provider that cannot be
/// created by the container fails the lookup with the exception of the container, which the lease reports as a failure of the provider.
/// </para>
/// </remarks>
/// <param name="services">The service provider that holds the registrations.</param>
internal sealed class ServiceProviderCapabilityRegistry(IServiceProvider services) : IDeviceCapabilityRegistry
{
	/// <summary>Gets the registry of a client that has no plugin: it knows no provider.</summary>
	/// <value>A registry that returns an empty list for every facility.</value>
	internal static IDeviceCapabilityRegistry None { get; } = new EmptyRegistry();

	/// <inheritdoc/>
	public IReadOnlyList<IDeviceCapabilityProvider<T>> GetProviders<T>()
		where T : class => [.. services.GetServices<IDeviceCapabilityProvider<T>>()];

	private sealed class EmptyRegistry : IDeviceCapabilityRegistry
	{
		public IReadOnlyList<IDeviceCapabilityProvider<T>> GetProviders<T>()
			where T : class => [];
	}
}
