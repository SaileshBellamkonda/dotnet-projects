// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// Extension methods that register the classifiers of failures of a NetTiller container.
/// </summary>
/// <remarks>
/// <para>
/// A static class because its members are extension methods on <see cref="INetTillerBuilder"/>. The classifiers form an ordered seam of the whole container: every credential domain shares one chain
/// (<see cref="FailureClassifierChain"/>), in registration order. A call from the builder of a credential domain is recorded as information that it applies to every domain. Each method records itself in the feature log
/// (<see cref="FeatureCatalog"/>) under the owner of NetTiller.Core, with the name of the classifier type as the key.
/// </para>
/// </remarks>
public static class FailureClassifierBuilderExtensions
{
	/// <summary>Adds <typeparamref name="T"/> to the classifiers of failures.</summary>
	/// <typeparam name="T">The classifier implementation; it is created by the container as a singleton.</typeparam>
	/// <param name="builder">The NetTiller builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Scope: the whole container.</b> The classifier is asked after the ones added before it. It is added once: adding the same implementation again, from this or another builder, changes nothing. Two different
	/// classifiers are two items, also when their types share a simple name. The chain is read when it is first resolved; a classifier added after that is not seen.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder AddFailureClassifier<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] T>(this INetTillerBuilder builder)
		where T : class, IFailureClassifier
	{
		ArgumentNullException.ThrowIfNull(builder);

		builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IFailureClassifier, T>());
		_ = FeatureOperations.Add(builder, FeatureOwners.CORE, FeatureSeams.FAILURE_CLASSIFIER, FeatureOperations.KeyOf(builder, FeatureSeams.FAILURE_CLASSIFIER, typeof(T)), FeatureScope.Container);
		return builder;
	}

	/// <summary>Removes <typeparamref name="T"/> from the classifiers of failures.</summary>
	/// <typeparam name="T">The classifier implementation.</typeparam>
	/// <param name="builder">The NetTiller builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Scope: the whole container.</b> Every registration of the implementation is removed, whoever made it; removing a classifier that is not there is information, not a problem. The other classifiers keep their order.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder RemoveFailureClassifier<T>(this INetTillerBuilder builder)
		where T : class, IFailureClassifier
	{
		ArgumentNullException.ThrowIfNull(builder);

		_ = SinkRegistrations.RemoveAll(builder.Services, typeof(IFailureClassifier), serviceKey: null, typeof(T));
		_ = FeatureOperations.Remove(builder, FeatureOwners.CORE, FeatureSeams.FAILURE_CLASSIFIER, FeatureOperations.KeyOf(builder, FeatureSeams.FAILURE_CLASSIFIER, typeof(T)), FeatureScope.Container);
		return builder;
	}

	/// <summary>Moves classifiers to the front of the chain, in the order given.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="order">The implementation types of the classifiers that are asked first, in the order they are asked. The classifiers that are not listed follow, in their registration order.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="order"/> is <see langword="null"/>, or <paramref name="order"/> holds <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Scope: the whole container.</b> A listed type that was not added with <see cref="AddFailureClassifier{T}"/> is a problem with fixed text, and the other types are still moved: a verb that the host called must not do
	/// nothing without saying so. The order is positional; classifiers have no numeric priority.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder UpdateFailureClassifierOrder(this INetTillerBuilder builder, params IEnumerable<Type> order)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(order);

		Type[] types = [.. order];
		foreach (Type type in types)
		{
			ArgumentNullException.ThrowIfNull(type, nameof(order));
		}

		List<Type> listed = [];
		foreach (Type type in types.Distinct())
		{
			if (FeatureOperations.Update(builder, FeatureOwners.CORE, FeatureSeams.FAILURE_CLASSIFIER, FeatureOperations.KeyOf(builder, FeatureSeams.FAILURE_CLASSIFIER, type), FeatureScope.Container))
			{
				listed.Add(type);
			}
		}

		MoveToFront(builder.Services, listed);
		return builder;
	}

	// The classifiers keep the slots they have among the other registrations of the collection; only the order among them changes. The listed ones take the first slots in the order listed, the others follow in their order.
	private static void MoveToFront(IServiceCollection services, List<Type> listed)
	{
		List<int> slots = [];
		List<ServiceDescriptor> classifiers = [];
		for (int index = 0; index < services.Count; index++)
		{
			if (IsClassifier(services[index]))
			{
				slots.Add(index);
				classifiers.Add(services[index]);
			}
		}

		List<ServiceDescriptor> ordered = [.. listed.SelectMany(type => classifiers.Where(descriptor => ImplementationOf(descriptor) == type)), .. classifiers.Where(descriptor => ImplementationOf(descriptor) is not { } type || !listed.Contains(type))];
		for (int position = 0; position < slots.Count; position++)
		{
			services[slots[position]] = ordered[position];
		}
	}

	private static bool IsClassifier(ServiceDescriptor descriptor) => descriptor.ServiceType == typeof(IFailureClassifier) && !descriptor.IsKeyedService;

	private static Type? ImplementationOf(ServiceDescriptor descriptor) => descriptor.ImplementationType ?? descriptor.ImplementationInstance?.GetType();
}
