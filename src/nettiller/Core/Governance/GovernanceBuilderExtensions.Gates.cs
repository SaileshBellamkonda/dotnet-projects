// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

public static partial class GovernanceBuilderExtensions
{
	/// <summary>Adds <typeparamref name="T"/> to the gates that judge the text a session writes for its caller.</summary>
	/// <typeparam name="T">The gate implementation; it is created by the container as a singleton.</typeparam>
	/// <param name="builder">The governance scope builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Opt-in.</b> No gate is registered by default, and a container without one asks nothing. The gate is shared by every credential domain whichever builder adds it, and registered once by type: adding the same type again, as a
	/// type or as an instance, changes nothing. The gates are asked in registration order, all must allow, the first denial wins, and a gate that throws or answers nothing denies; see <see cref="ISessionWriteGate"/> for what it is
	/// asked and what it is not.
	/// </para>
	/// <para>
	/// <b>Scope: the whole container.</b> The verb is recorded in the feature log on the governance seam with the container scope, under the owner of NetTiller.Core, with a key that holds the kind (<c>session-write-gate</c>) and the name of
	/// the type. A call from the builder of a credential domain is information that it applies to every domain, never a problem. The client gives the composed gate to every session it opens, so the product steps and activities, a
	/// leased session and <see cref="INetTillerClient.ExecuteAsync{T}"/> are all covered with no change to them. A session that was built by hand is governed only when its author sets <see cref="DeviceConnectionOptions.WriteGate"/>.
	/// </para>
	/// </remarks>
	public static IGovernanceBuilder AddSessionWriteGate<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] T>(this IGovernanceBuilder builder)
		where T : class, ISessionWriteGate
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (FeatureOperations.Add(builder, FeatureOwners.CORE, FeatureSeams.GOVERNANCE, FeatureOperations.KeyOf(builder, FeatureSeams.GOVERNANCE, SESSION_WRITE_GATE, typeof(T)), FeatureScope.Container)
			&& !SinkRegistrations.Holds(builder.Services, typeof(ISessionWriteGate), serviceKey: null, typeof(T)))
		{
			builder.Services.AddSingleton<ISessionWriteGate, T>();
		}

		return builder;
	}

	/// <summary>Adds an instance to the gates that judge the text a session writes for its caller.</summary>
	/// <param name="builder">The governance scope builder.</param>
	/// <param name="gate">The gate; the container does not dispose it.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="gate"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>The domains and the rule of one gate of each type are those of <see cref="AddSessionWriteGate{T}"/>: adding a second instance of a type that is registered does nothing, and the first one stays. The instance is shared by all callers, so it must be safe for concurrent calls.</para>
	/// </remarks>
	public static IGovernanceBuilder AddSessionWriteGate(this IGovernanceBuilder builder, ISessionWriteGate gate)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(gate);

		if (FeatureOperations.Add(builder, FeatureOwners.CORE, FeatureSeams.GOVERNANCE, FeatureOperations.KeyOf(builder, FeatureSeams.GOVERNANCE, SESSION_WRITE_GATE, gate.GetType()), FeatureScope.Container)
			&& !SinkRegistrations.Holds(builder.Services, typeof(ISessionWriteGate), serviceKey: null, gate.GetType()))
		{
			builder.Services.AddSingleton(gate);
		}

		return builder;
	}

	/// <summary>Removes <typeparamref name="T"/> from the gates that judge the text a session writes for its caller.</summary>
	/// <typeparam name="T">The gate implementation.</typeparam>
	/// <param name="builder">The governance scope builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>Every registration of the gate type is removed, whether it was added as a type or as an instance and whoever made it. Removing a gate that is not there is information, not a problem. The other gates keep their order. Like the verbs that add it, it applies to the whole container.</para>
	/// </remarks>
	public static IGovernanceBuilder RemoveSessionWriteGate<T>(this IGovernanceBuilder builder)
		where T : class, ISessionWriteGate
	{
		ArgumentNullException.ThrowIfNull(builder);

		return Remove(builder, typeof(ISessionWriteGate), SESSION_WRITE_GATE, typeof(T));
	}

	/// <summary>Removes the gate of the type of an instance from the gates that judge the text a session writes for its caller.</summary>
	/// <param name="builder">The governance scope builder.</param>
	/// <param name="gate">An instance of the type to remove; the gate that was added is removed, whichever instance it is.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="gate"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>The rules are those of <see cref="RemoveSessionWriteGate{T}"/>: gates are identified by their type, as <see cref="AddSessionWriteGate(IGovernanceBuilder, ISessionWriteGate)"/> identifies them.</para>
	/// </remarks>
	public static IGovernanceBuilder RemoveSessionWriteGate(this IGovernanceBuilder builder, ISessionWriteGate gate)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(gate);

		return Remove(builder, typeof(ISessionWriteGate), SESSION_WRITE_GATE, gate.GetType());
	}

	/// <summary>Adds <typeparamref name="T"/> to the guards that decide whether a connection to a device may be made.</summary>
	/// <typeparam name="T">The guard implementation; it is created by the container as a singleton.</typeparam>
	/// <param name="builder">The governance scope builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Opt-in.</b> No guard is registered by default, and a container without one asks nothing. The guard is shared by every credential domain whichever builder adds it, and registered once by type: adding the same type again, as a
	/// type or as an instance, changes nothing. The guards are asked in registration order, all must allow, the first refusal stops the chain, and a guard that throws or answers nothing refuses; see <see cref="IConnectionGuard"/> for
	/// where it is asked and how it learns how an attempt ended.
	/// </para>
	/// <para>
	/// <b>Scope: the whole container.</b> The verb is recorded in the feature log on the governance seam with the container scope, under the owner of NetTiller.Core, with a key that holds the kind (<c>connection-guard</c>) and the name of
	/// the type. A call from the builder of a credential domain is information that it applies to every domain, never a problem. The client asks the guards of the container at every place where it opens a connection, so the product
	/// steps and activities, a probe, a detection, a leased session and a file transfer are all covered with no change to them.
	/// </para>
	/// </remarks>
	public static IGovernanceBuilder AddConnectionGuard<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] T>(this IGovernanceBuilder builder)
		where T : class, IConnectionGuard
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (FeatureOperations.Add(builder, FeatureOwners.CORE, FeatureSeams.GOVERNANCE, FeatureOperations.KeyOf(builder, FeatureSeams.GOVERNANCE, CONNECTION_GUARD, typeof(T)), FeatureScope.Container)
			&& !SinkRegistrations.Holds(builder.Services, typeof(IConnectionGuard), serviceKey: null, typeof(T)))
		{
			builder.Services.AddSingleton<IConnectionGuard, T>();
		}

		return builder;
	}

	/// <summary>Adds an instance to the guards that decide whether a connection to a device may be made.</summary>
	/// <param name="builder">The governance scope builder.</param>
	/// <param name="guard">The guard; the container does not dispose it.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="guard"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>The domains and the rule of one guard of each type are those of <see cref="AddConnectionGuard{T}"/>: adding a second instance of a type that is registered does nothing, and the first one stays. The instance is shared by all callers, so it must be safe for concurrent calls.</para>
	/// </remarks>
	public static IGovernanceBuilder AddConnectionGuard(this IGovernanceBuilder builder, IConnectionGuard guard)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(guard);

		if (FeatureOperations.Add(builder, FeatureOwners.CORE, FeatureSeams.GOVERNANCE, FeatureOperations.KeyOf(builder, FeatureSeams.GOVERNANCE, CONNECTION_GUARD, guard.GetType()), FeatureScope.Container)
			&& !SinkRegistrations.Holds(builder.Services, typeof(IConnectionGuard), serviceKey: null, guard.GetType()))
		{
			builder.Services.AddSingleton(guard);
		}

		return builder;
	}

	/// <summary>Removes <typeparamref name="T"/> from the guards that decide whether a connection to a device may be made.</summary>
	/// <typeparam name="T">The guard implementation.</typeparam>
	/// <param name="builder">The governance scope builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>Every registration of the guard type is removed, whether it was added as a type or as an instance and whoever made it. Removing a guard that is not there is information, not a problem. The other guards keep their order. Like the verbs that add it, it applies to the whole container.</para>
	/// </remarks>
	public static IGovernanceBuilder RemoveConnectionGuard<T>(this IGovernanceBuilder builder)
		where T : class, IConnectionGuard
	{
		ArgumentNullException.ThrowIfNull(builder);

		return Remove(builder, typeof(IConnectionGuard), CONNECTION_GUARD, typeof(T));
	}

	/// <summary>Removes the guard of the type of an instance from the guards that decide whether a connection to a device may be made.</summary>
	/// <param name="builder">The governance scope builder.</param>
	/// <param name="guard">An instance of the type to remove; the guard that was added is removed, whichever instance it is.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="guard"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>The rules are those of <see cref="RemoveConnectionGuard{T}"/>: guards are identified by their type, as <see cref="AddConnectionGuard(IGovernanceBuilder, IConnectionGuard)"/> identifies them.</para>
	/// </remarks>
	public static IGovernanceBuilder RemoveConnectionGuard(this IGovernanceBuilder builder, IConnectionGuard guard)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(guard);

		return Remove(builder, typeof(IConnectionGuard), CONNECTION_GUARD, guard.GetType());
	}
}
