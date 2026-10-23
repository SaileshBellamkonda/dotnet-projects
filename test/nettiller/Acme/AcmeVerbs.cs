// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Acme;

/// <summary>
/// The verbs of the Acme package, a stand-in for a package outside NetTiller: one verb that selects the implementation of an exclusive seam, and an add, a remove and an update verb for the items of a collection, each written with the public
/// feature operations of NetTiller.Core and the owner constant of this assembly.
/// </summary>
/// <remarks>
/// <para>
/// A package author copies this shape. Each verb checks its argument, registers what the item owns in <see cref="IFeatureBuilder.Services"/>, and hands the claim to <see cref="FeatureOperations"/> with the owner first, so that the feature
/// log decides what the call means (replace, conflict, nothing to remove, nothing to update) and writes the record and the finding; the verb computes no finding of its own. The verbs of NetTiller.Core use the same operations.
/// </para>
/// <para>
/// The owner is the full name of the assembly of the package, written as a constant, so that the package stays trimmable and native-AOT compatible; <see cref="AcmeOwnerTests"/> compares the constant with the name of the assembly.
/// </para>
/// </remarks>
internal static class AcmeVerbs
{
	/// <summary>The owner of what the Acme verbs register: the full name of this assembly.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Acme.Tests";

	// The kind that the key of an Acme policy starts with, so that the key tells the item from the items of other packages on the same seam.
	private const string POLICY_KIND = "acme-policy";

	/// <summary>Selects the Acme actor provider as the provider of the whole container, replacing the one selected before.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static INetTillerBuilder UseAcmeActorProvider(this INetTillerBuilder builder) => builder.UseAcmeActorProvider<AcmeActorProvider>();

	/// <summary>Selects an actor provider of the Acme package, whatever its type, as the provider of the whole container, replacing the one selected before.</summary>
	/// <typeparam name="T">The actor provider.</typeparam>
	/// <param name="builder">The NetTiller builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static INetTillerBuilder UseAcmeActorProvider<T>(this INetTillerBuilder builder)
		where T : class, IActorProvider
	{
		ArgumentNullException.ThrowIfNull(builder);

		builder.Services.RemoveAll<IActorProvider>();
		builder.Services.AddSingleton<IActorProvider, T>();
		FeatureOperations.Select(builder, OWNER, FeatureSeams.ACTOR_PROVIDER, FeatureNames.OfType(typeof(T)), FeatureScope.Container);
		return builder;
	}

	/// <summary>Adds the Acme command policy to the governance of the container, once.</summary>
	/// <param name="builder">The governance builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static IGovernanceBuilder AddAcmePolicy(this IGovernanceBuilder builder) => builder.AddAcmePolicy<AcmePolicy>();

	/// <summary>Adds a command policy of the Acme package, whatever its type, to the governance of the container, once.</summary>
	/// <typeparam name="T">The command policy.</typeparam>
	/// <param name="builder">The governance builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static IGovernanceBuilder AddAcmePolicy<T>(this IGovernanceBuilder builder)
		where T : class, ICommandPolicy
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (FeatureOperations.Add(builder, OWNER, FeatureSeams.GOVERNANCE, PolicyKey<T>(), FeatureScope.Container)
			&& !Holds(builder.Services, typeof(ICommandPolicy), serviceKey: null, typeof(T)))
		{
			builder.Services.AddSingleton<ICommandPolicy, T>();
		}

		return builder;
	}

	/// <summary>Removes the Acme command policy from the governance of the container, whoever added it.</summary>
	/// <param name="builder">The governance builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static IGovernanceBuilder RemoveAcmePolicy(this IGovernanceBuilder builder) => builder.RemoveAcmePolicy<AcmePolicy>();

	/// <summary>Removes a command policy of the Acme package, whatever its type, from the governance of the container, whoever added it.</summary>
	/// <typeparam name="T">The command policy.</typeparam>
	/// <param name="builder">The governance builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static IGovernanceBuilder RemoveAcmePolicy<T>(this IGovernanceBuilder builder)
		where T : class, ICommandPolicy
	{
		ArgumentNullException.ThrowIfNull(builder);

		RemoveRegistrations(builder.Services, typeof(ICommandPolicy), serviceKey: null, typeof(T));
		_ = FeatureOperations.Remove(builder, OWNER, FeatureSeams.GOVERNANCE, PolicyKey<T>(), FeatureScope.Container);
		return builder;
	}

	/// <summary>Updates the Acme command policy of the governance of the container.</summary>
	/// <param name="builder">The governance builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>The policy has no options, so an update only claims the item: the log records it when the item is in force and reports a problem when it is not.</remarks>
	internal static IGovernanceBuilder UpdateAcmePolicy(this IGovernanceBuilder builder) => builder.UpdateAcmePolicy<AcmePolicy>();

	/// <summary>Updates a command policy of the Acme package, whatever its type, in the governance of the container.</summary>
	/// <typeparam name="T">The command policy.</typeparam>
	/// <param name="builder">The governance builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>The policy has no options, so an update only claims the item: the log records it when the item is in force and reports a problem when it is not.</remarks>
	internal static IGovernanceBuilder UpdateAcmePolicy<T>(this IGovernanceBuilder builder)
		where T : class, ICommandPolicy
	{
		ArgumentNullException.ThrowIfNull(builder);

		_ = FeatureOperations.Update(builder, OWNER, FeatureSeams.GOVERNANCE, PolicyKey<T>(), FeatureScope.Container);
		return builder;
	}

	/// <summary>Gives the key under which the Acme command policy is recorded on the governance seam.</summary>
	/// <returns>The kind, a dot and the name of the type.</returns>
	internal static string PolicyKey() => PolicyKey<AcmePolicy>();

	/// <summary>Gives the key under which a command policy of the Acme package is recorded on the governance seam.</summary>
	/// <typeparam name="T">The command policy.</typeparam>
	/// <returns>The kind, a dot and the name of the type; the types of the package have names that differ, so no two share a key.</returns>
	internal static string PolicyKey<T>() => $"{POLICY_KIND}.{FeatureNames.OfType(typeof(T))}";

	/// <summary>Gets whether a service collection holds a registration of an implementation type for a service key, so that a verb registers what an item owns once.</summary>
	/// <param name="services">The service collection.</param>
	/// <param name="serviceType">The service type of the registrations.</param>
	/// <param name="serviceKey">The service key, or <see langword="null"/> for the registrations without one.</param>
	/// <param name="implementation">The implementation type.</param>
	/// <returns><see langword="true"/> when a registration for the key names the type or holds an instance of it.</returns>
	internal static bool Holds(IServiceCollection services, Type serviceType, string? serviceKey, Type implementation) =>
		services.Any(descriptor => IsOf(descriptor, serviceType, serviceKey, implementation));

	/// <summary>Removes every registration of an implementation type for a service key, which is what a removal of an item of the package drops.</summary>
	/// <param name="services">The service collection.</param>
	/// <param name="serviceType">The service type of the registrations.</param>
	/// <param name="serviceKey">The service key, or <see langword="null"/> for the registrations without one.</param>
	/// <param name="implementation">The implementation type.</param>
	internal static void RemoveRegistrations(IServiceCollection services, Type serviceType, string? serviceKey, Type implementation)
	{
		for (int index = services.Count - 1; index >= 0; index--)
		{
			if (IsOf(services[index], serviceType, serviceKey, implementation))
			{
				services.RemoveAt(index);
			}
		}
	}

	// A registration of a factory names no type, so it is not taken for any: a package registers its items by type or by instance.
	private static bool IsOf(ServiceDescriptor descriptor, Type serviceType, string? serviceKey, Type implementation)
	{
		if (descriptor.ServiceType != serviceType || descriptor.IsKeyedService != (serviceKey is not null))
		{
			return false;
		}

		return descriptor.IsKeyedService
			? Equals(descriptor.ServiceKey, serviceKey) && (descriptor.KeyedImplementationInstance?.GetType() ?? descriptor.KeyedImplementationType) == implementation
			: (descriptor.ImplementationInstance?.GetType() ?? descriptor.ImplementationType) == implementation;
	}

	/// <summary>The second actor provider that the Acme package supplies; it knows nobody.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeOtherActorProvider : IActorProvider
	{
		/// <inheritdoc/>
		public OperationActor? GetActor() => null;
	}

	/// <summary>The command policy that the Acme package supplies as its second one; it allows every command.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeOtherPolicy : ICommandPolicy
	{
		/// <inheritdoc/>
		public CommandPolicyDecision Evaluate(PolicyContext context, IReadOnlyList<string> commands) => CommandPolicyDecision.Allow();
	}

	/// <summary>The actor provider that the Acme package supplies; it knows nobody.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeActorProvider : IActorProvider
	{
		/// <inheritdoc/>
		public OperationActor? GetActor() => null;
	}

	/// <summary>The command policy that the Acme package supplies; it allows every command.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmePolicy : ICommandPolicy
	{
		/// <inheritdoc/>
		public CommandPolicyDecision Evaluate(PolicyContext context, IReadOnlyList<string> commands) => CommandPolicyDecision.Allow();
	}
}
