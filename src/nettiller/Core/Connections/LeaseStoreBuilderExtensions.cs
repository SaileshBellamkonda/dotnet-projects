// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Extension methods that select the store behind the lease coordinator of the container: a store of a type, or a store that the host created.
/// </summary>
/// <remarks>
/// <para>
/// A static class because its members are extension methods on <see cref="INetTillerBuilder"/>. The lease store shares the exclusive seam of the lease coordinator (<see cref="FeatureSeams.LEASE_COORDINATOR"/>, "the
/// coordinator, or the store behind it"): the container has one lease coordinator, and a store is chosen by replacing it with a coordinator that keeps its leases in that store. So a store replaces the coordinator that was
/// there, and <see cref="NetTillerBuilderExtensions.UseLeaseCoordinator{T}"/> replaces the store in turn. Every verb is flat on the root builder, belongs to the whole container (a keyed builder registers the same single
/// store, shared by every credential domain), and is recorded in the feature log under the owner of NetTiller.Core, with the name of the store type as the key.
/// </para>
/// <para>
/// The coordinator is built from the store, the <see cref="TimeProvider"/> and the logger of the container. It limits the sessions to a device through the store, renews each lease at a third of its time-to-live, cancels
/// <see cref="DeviceLease.LostToken"/> when a lease is lost, and applies the failure policy of each request when the store cannot be reached: an operation that changes a device fails with a
/// <see cref="DeviceLeaseStoreException"/>, and a call that only reads (a configuration read, a probe, a detection of
/// the device type) goes on under the limit of the process with the fencing token 0. The client still reaches the
/// coordinator through the wrapper that counts the slots for the health checks.
/// </para>
/// <para>
/// A package that supplies a store of its own writes its verb on the public feature operations, with its own owner, and wires the coordinator with <see cref="AddStoreBackedCoordinator"/>.
/// </para>
/// </remarks>
public static class LeaseStoreBuilderExtensions
{
	/// <summary>Uses <typeparamref name="T"/> as the store behind the lease coordinator, in place of the in-process coordinator or any earlier registration.</summary>
	/// <typeparam name="T">The store implementation; it is created by the container as a singleton.</typeparam>
	/// <param name="builder">The NetTiller builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Shared by every credential domain.</b> The store counts the sessions of a device, not of a credential domain, so a keyed builder registers the same single store as the default one and no domain has one of its own.
	/// The call removes every registration of <see cref="IDeviceLeaseStore"/> and of <see cref="IDeviceLeaseCoordinator"/>, including a coordinator that the host registered in the service collection before or after
	/// <c>AddNetTiller</c>, and registers the store and a coordinator over it. The container disposes the store when it created it, and the coordinator with it, which stops the heartbeat of every lease still held.
	/// </para>
	/// <para>
	/// <b>Last registration wins</b>, as for <see cref="NetTillerBuilderExtensions.UseLeaseCoordinator{T}"/>: a later selection from the same builder, a store or a coordinator, replaces this one and is information. A later
	/// selection from another builder, the default one or one with a service key, is a conflict that only the order of the calls would settle, so it is reported instead, with fixed text, among the failures of the validation
	/// of <see cref="NetTillerOptions"/> (<c>ValidateOnStart</c> fails the host start; otherwise the first use of the client throws an <see cref="OptionsValidationException"/>); the container keeps the last registration. The same
	/// store selected from two builders is a conflict too: select it from one builder only.
	/// </para>
	/// <para>
	/// A store must keep the contract of <see cref="IDeviceLeaseStore"/>; the lease store scenarios of <c>NetTiller.Testing</c> (<c>LeaseStoreContractScenarios</c>, run through a test adapter such as the <c>LeaseStoreContractTests</c> of the repository test kit) check it.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder UseLeaseStore<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] T>(this INetTillerBuilder builder)
		where T : class, IDeviceLeaseStore
	{
		ArgumentNullException.ThrowIfNull(builder);

		ReplaceLeaseServices(builder.Services);
		builder.Services.AddSingleton<IDeviceLeaseStore, T>();
		_ = builder.Services.AddStoreBackedCoordinator();
		FeatureOperations.Select(builder, FeatureOwners.CORE, FeatureSeams.LEASE_COORDINATOR, FeatureNames.OfType(typeof(T)), FeatureScope.Container);
		return builder;
	}

	/// <summary>Uses <paramref name="store"/> as the store behind the lease coordinator, in place of the in-process coordinator or any earlier registration.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="store">The store; the container uses this instance and does not dispose it, so two containers can share one store, as two workers do.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="store"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The rules are those of <see cref="UseLeaseStore{T}"/>: the store is shared by every credential domain, replaces the lease coordinator and any earlier store, and a selection from a second builder is reported as a
	/// problem. The feature log records the name of the type of the instance, so two instances of one type are one key; the instance is owned by the caller. A store that keeps time on a clock of its own (for
	/// example an in-memory store built with a fake clock in a test) agrees with the coordinator only when both use the same clock; the clock of the coordinator is the <see cref="TimeProvider"/> of the container.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder UseLeaseStore(this INetTillerBuilder builder, IDeviceLeaseStore store)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(store);

		ReplaceLeaseServices(builder.Services);
		builder.Services.AddSingleton(store);
		_ = builder.Services.AddStoreBackedCoordinator();
		FeatureOperations.Select(builder, FeatureOwners.CORE, FeatureSeams.LEASE_COORDINATOR, FeatureNames.OfType(store.GetType()), FeatureScope.Container);
		return builder;
	}

	/// <summary>Registers a lease coordinator that keeps its leases in the <see cref="IDeviceLeaseStore"/> of the container.</summary>
	/// <param name="services">The service collection.</param>
	/// <returns>The same <paramref name="services"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// This is the wiring that <see cref="UseLeaseStore{T}"/> performs after it registered the store. A package that supplies a store of its own writes its verb with it: the registration of the store, this call, and
	/// <see cref="FeatureOperations.Select"/> under the owner of the package, so the feature log names the package and not <c>NetTiller.Core</c>. The coordinator is a singleton that the container creates from the store, the
	/// <see cref="TimeProvider"/> and the logger of the container when the first client asks for it, and the container disposes it, which stops the heartbeat of every lease still held.
	/// </para>
	/// <para>
	/// The call registers the coordinator and removes nothing: the verb removes every earlier registration of <see cref="IDeviceLeaseStore"/> and of <see cref="IDeviceLeaseCoordinator"/> before it registers its own, as
	/// <see cref="UseLeaseStore{T}"/> does.
	/// </para>
	/// </remarks>
	public static IServiceCollection AddStoreBackedCoordinator(this IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		return services.AddSingleton<IDeviceLeaseCoordinator>(static provider => new StoreBackedDeviceLeaseCoordinator(
			provider.GetRequiredService<IDeviceLeaseStore>(),
			provider.GetRequiredService<TimeProvider>(),
			provider.GetService<ILogger<StoreBackedDeviceLeaseCoordinator>>()));
	}

	// A store and a coordinator are one choice of the container: whatever was registered for either goes.
	private static void ReplaceLeaseServices(IServiceCollection services)
	{
		services.RemoveAll<IDeviceLeaseStore>();
		services.RemoveAll<IDeviceLeaseCoordinator>();
	}
}
