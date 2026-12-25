// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// Extension methods on the state scope that register lifecycle sources and take them away again.
/// </summary>
/// <remarks>
/// <para>
/// A static class because its members are extension methods on <see cref="IStateBuilder"/>. The sources are singletons of the container, shared by every credential domain, and a host reads them as the
/// <see cref="IDeviceLifecycleSource"/> services, in the order they were added. Nothing looks a source up by its name, so every distinct type and every distinct instance is registered, also when two of them share a name.
/// </para>
/// <para>
/// Every verb records itself in the feature log (<see cref="FeatureCatalog"/>) with the container scope, under the owner of this package, on the seam <c>lifecycle-source</c>. A source that is added by type is recorded under
/// the name of its type, because its <see cref="IDeviceLifecycleSource.Name"/> is known only once the container creates it; a source that is added as an instance is recorded under its name. Sources that share such a key
/// stand in the log as one entry, which the removal of any of them takes out of force. A call from the builder of a credential domain is information that it applies to every domain.
/// </para>
/// </remarks>
public static class LifecycleSourceBuilderExtensions
{
	/// <summary>The owner the verbs record in the feature log: the full name of the assembly that defines them.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Inventory";

	/// <summary>The seam of the feature log that the verbs record on.</summary>
	internal const string SEAM = "lifecycle-source";

	/// <summary>Registers a lifecycle source.</summary>
	/// <typeparam name="TSource">The source; it is created by the container as a singleton, so it must be safe for concurrent calls.</typeparam>
	/// <param name="builder">The state scope builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Adding the same type again, from this or another credential domain, changes nothing. An instance of the type that was added before does not count: the type is added next to it. Two types with the same simple name, or
	/// with the same <see cref="IDeviceLifecycleSource.Name"/>, are both registered.
	/// </remarks>
	public static IStateBuilder AddLifecycleSource<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TSource>(this IStateBuilder builder)
		where TSource : class, IDeviceLifecycleSource
	{
		ArgumentNullException.ThrowIfNull(builder);

		// The answer of the log is not the test: two types may share a simple name and so a key. Not TryAddEnumerable either: it takes an instance of the type for a registration of the type and would drop this one.
		_ = FeatureOperations.Add(builder, OWNER, SEAM, FeatureNames.OfType(typeof(TSource)), FeatureScope.Container);
		if (!builder.Services.Any(static descriptor => IsLifecycleSource(descriptor) && descriptor.ImplementationType == typeof(TSource)))
		{
			_ = builder.Services.AddSingleton<IDeviceLifecycleSource, TSource>();
		}

		return builder;
	}

	/// <summary>Registers a lifecycle source that was created by the caller.</summary>
	/// <param name="builder">The state scope builder.</param>
	/// <param name="source">The source; it is used as a singleton, so it must be safe for concurrent calls.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="source"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Unlike the registration by type, every distinct instance is registered, because instances of one type differ by their configuration (a source for each of two files). Adding the same instance again changes nothing.
	/// The container does not dispose an instance it was given.
	/// </remarks>
	public static IStateBuilder AddLifecycleSource(this IStateBuilder builder, IDeviceLifecycleSource source)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(source);

		_ = FeatureOperations.Add(builder, OWNER, SEAM, KeyOf(source), FeatureScope.Container);
		if (!builder.Services.Any(descriptor => IsLifecycleSource(descriptor) && ReferenceEquals(descriptor.ImplementationInstance, source)))
		{
			_ = builder.Services.AddSingleton(source);
		}

		return builder;
	}

	/// <summary>Removes a lifecycle source that was registered by type.</summary>
	/// <typeparam name="TSource">The source implementation.</typeparam>
	/// <param name="builder">The state scope builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>Every registration of the type that was made by type is removed. Instances of the type stay; see <see cref="RemoveLifecycleSource(IStateBuilder, IDeviceLifecycleSource)"/>. Removing a source that is not there is information, not a problem.</remarks>
	public static IStateBuilder RemoveLifecycleSource<TSource>(this IStateBuilder builder)
		where TSource : class, IDeviceLifecycleSource
	{
		ArgumentNullException.ThrowIfNull(builder);

		Unregister(builder.Services, static descriptor => descriptor.ImplementationType == typeof(TSource));
		_ = FeatureOperations.Remove(builder, OWNER, SEAM, FeatureNames.OfType(typeof(TSource)), FeatureScope.Container);
		return builder;
	}

	/// <summary>Removes a lifecycle source that was registered as an instance.</summary>
	/// <param name="builder">The state scope builder.</param>
	/// <param name="source">The instance that was registered; it is found by reference.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="source"/> is <see langword="null"/>.</exception>
	/// <remarks>Removing a source that is not there is information, not a problem. The instance stays with the caller.</remarks>
	public static IStateBuilder RemoveLifecycleSource(this IStateBuilder builder, IDeviceLifecycleSource source)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(source);

		Unregister(builder.Services, descriptor => ReferenceEquals(descriptor.ImplementationInstance, source));
		_ = FeatureOperations.Remove(builder, OWNER, SEAM, KeyOf(source), FeatureScope.Container);
		return builder;
	}

	private static string KeyOf(IDeviceLifecycleSource source) => FeatureNames.IsValidName(source.Name) ? source.Name : FeatureNames.OfType(source.GetType());

	private static bool IsLifecycleSource(ServiceDescriptor descriptor) => !descriptor.IsKeyedService && descriptor.ServiceType == typeof(IDeviceLifecycleSource);

	private static void Unregister(IServiceCollection services, Func<ServiceDescriptor, bool> matches)
	{
		for (int index = services.Count - 1; index >= 0; index--)
		{
			if (IsLifecycleSource(services[index]) && matches(services[index]))
			{
				services.RemoveAt(index);
			}
		}
	}
}
