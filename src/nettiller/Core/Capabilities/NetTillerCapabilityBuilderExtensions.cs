// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Capabilities;

/// <summary>
/// Extension methods on the capabilities scope that register the capability providers of a package.
/// </summary>
/// <remarks>
/// <para>
/// A static class because its members are extension methods on <see cref="ICapabilitiesBuilder"/>, the scope that <see cref="FeatureScopeExtensions.ConfigureCapabilities"/> opens. The verb of a package calls them; the
/// first-party protocol packages register their providers this way, so a package of a third party has the same seam.
/// </para>
/// </remarks>
public static class NetTillerCapabilityBuilderExtensions
{
	/// <summary>Registers a provider of a facility.</summary>
	/// <typeparam name="TCapability">The facility the provider offers: an interface or a sealed type of the package.</typeparam>
	/// <typeparam name="TProvider">The provider; it is created by the container as a singleton, so it is shared by every lease and must be safe for concurrent calls.</typeparam>
	/// <param name="builder">The capabilities scope builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// Providers of one facility are asked in the order they were registered, and the first that answers with a value serves the lease (see <see cref="IDeviceCapabilityProvider{T}"/>). Registering the same
	/// provider type again, from this or another credential domain, changes nothing, so a verb that is called once per domain registers its providers once. The providers are shared by every domain of the container.
	/// </para>
	/// <para>
	/// <b>Scope: the whole container.</b> The call is recorded in the feature log (<see cref="FeatureCatalog"/>) on the capability-provider seam with the container scope, under the owner of NetTiller.Core, with a key that holds
	/// the names of the facility and of the provider (<c>IFileTransferProvider.ScpCapabilityProvider</c>). A call from the builder of a credential domain is information that it applies to every domain, not a problem.
	/// </para>
	/// </remarks>
	public static ICapabilitiesBuilder AddCapabilityProvider<TCapability, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TProvider>(this ICapabilitiesBuilder builder)
		where TCapability : class
		where TProvider : class, IDeviceCapabilityProvider<TCapability>
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (FeatureOperations.Add(builder, FeatureOwners.CORE, FeatureSeams.CAPABILITY_PROVIDER, FeatureOperations.KeyOf(builder, FeatureSeams.CAPABILITY_PROVIDER, FeatureNames.OfType(typeof(TCapability)), typeof(TProvider)), FeatureScope.Container))
		{
			builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IDeviceCapabilityProvider<TCapability>, TProvider>());
		}

		return builder;
	}
}
