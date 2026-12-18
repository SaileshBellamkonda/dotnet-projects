// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Leasing.InMemory;

/// <summary>
/// Extension methods that select the in-memory store as the store behind the lease coordinator of the container.
/// </summary>
/// <remarks>
/// <para>
/// A static class because its members are extension methods on <see cref="INetTillerBuilder"/>. The verb is written on the public feature operations of <c>NetTiller.Core</c> with its own owner constant, the full name of
/// the assembly of this package, and its own registrations, so the feature log names this package as the owner of the selection and not <c>NetTiller.Core</c>. The verb belongs to the same exclusive seam as
/// <see cref="LeaseStoreBuilderExtensions.UseLeaseStore{T}(INetTillerBuilder)"/> (<see cref="FeatureSeams.LEASE_COORDINATOR"/>): the container has one lease coordinator, a store is chosen by replacing it with a coordinator that keeps its
/// leases in that store, and the selections of the two owners replace each other.
/// </para>
/// </remarks>
public static class InMemoryLeaseStoreBuilderExtensions
{
	/// <summary>The owner the verb of this package records in the feature log: the full name of the assembly that defines it.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Leasing.InMemory";

	/// <summary>Uses a new <see cref="InMemoryLeaseStore"/> as the store behind the lease coordinator, in place of the in-process coordinator or any earlier registration.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The rules are those of <see cref="LeaseStoreBuilderExtensions.UseLeaseStore{T}(INetTillerBuilder)"/>: the store belongs to the whole container and is shared by every credential domain, the call removes every registration of
	/// <see cref="IDeviceLeaseStore"/> and of <see cref="IDeviceLeaseCoordinator"/> (a coordinator that the host registered included), the last selection from the same builder wins, and a selection from a second builder is reported
	/// as a problem of the features. The store is created by the container with the <see cref="TimeProvider"/> of the container, the same clock the coordinator renews its leases on, so the two agree on the time. It limits the
	/// sessions of this process only, like the in-process default, but it honours the time-to-live and the failure policy and can lose a lease, which makes it the reference for a store that lives elsewhere (a database, a
	/// cache) and the way to test code that handles a lost lease. The selection is recorded under the owner of this package, with the name of <see cref="InMemoryLeaseStore"/> as the key.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder UseInMemoryLeaseStore(this INetTillerBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		_ = builder.Services.RemoveAll<IDeviceLeaseStore>();
		_ = builder.Services.RemoveAll<IDeviceLeaseCoordinator>();
		_ = builder.Services.AddSingleton<IDeviceLeaseStore>(static provider => new InMemoryLeaseStore(provider.GetRequiredService<TimeProvider>()));
		_ = builder.Services.AddStoreBackedCoordinator();
		FeatureOperations.Select(builder, OWNER, FeatureSeams.LEASE_COORDINATOR, FeatureNames.OfType(typeof(InMemoryLeaseStore)), FeatureScope.Container);
		return builder;
	}
}
