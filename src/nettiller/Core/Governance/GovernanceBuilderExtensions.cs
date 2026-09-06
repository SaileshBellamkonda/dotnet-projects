// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Extension methods on the governance scope that give the client governance: a sink for the audit events of its operations, hooks that approve or refuse an operation, policies that judge the commands of a request, gates that
/// judge the text a session writes for its caller, guards that decide whether a connection may be made, and filters that wrap every operation.
/// </summary>
/// <remarks>
/// <para>
/// A static class because its members are extension methods on <see cref="IGovernanceBuilder"/>, the scope that <see cref="FeatureScopeExtensions.ConfigureGovernance"/> opens. Sinks, hooks, policies and filters are all
/// <b>shared by every credential domain</b>: one added through a keyed builder serves the default domain too, and the domain of a call is in <see cref="DeviceOperationContext.CredentialDomain"/> (<see cref="AuditEvent.CredentialDomain"/>
/// for a sink). Every one of them is asked, in registration order.
/// </para>
/// <para>
/// A sink is registered once by type: a verb of a package that is called once for each credential domain, and creates its sink again each time, adds one sink and not one for each domain, so no
/// event is written twice. Adding a sink whose type is already registered does nothing, whichever overload added the first. When at least one sink is registered, the client puts an audit filter in front of the
/// operation filters and behind its own telemetry filter, so a refusal by an operation filter is audited and the span of the operation is still current when the sink is called; see <see cref="IAuditSink"/> for the contract.
/// </para>
/// <para>
/// An approval hook (<see cref="IApprovalHook"/>) is kept once by type in the same way. When at least one is registered, the client puts an approval filter behind the audit filter and in front of the operation filters, so a
/// denial is an audited operation (<see cref="AuditOutcome.Denied"/>) and a denied operation never reaches another
/// filter. A command policy (<see cref="ICommandPolicy"/>) is checked by the client before the pipeline, and its
/// refusal is audited as <see cref="AuditOutcome.Denied"/> too; a policy added by type or as an instance
/// is kept once by type, while each call of the callback form adds one more policy (the policies all have to allow, so two of them are the intersection of the two). An operation filter is kept once by type too. A session write
/// gate (<see cref="ISessionWriteGate"/>) is kept once by type as well; unlike the policy, which judges the request before the connection, it judges the exact text at the session, so it also covers what runs on a leased session and inside the
/// steps and activities of the product. It is opt-in: no gate is registered by default. A connection guard (<see cref="IConnectionGuard"/>) is kept once by type too; it is asked before every attempt to connect, so a rate limit, a
/// circuit breaker or a lockout guard sees each attempt of a call, a probe and a file transfer, and learns how it ended. It is opt-in as well: no guard is registered by default.
/// </para>
/// <para>
/// <b>Removing.</b> Each kind has a <c>Remove</c> verb for a type and, where the kind can be added as an instance, for an instance. Items are identified by their type, as the <c>Add</c> verbs identify them, so removing by an
/// instance removes the item of the type of that instance, whichever instance was added. Every registration of the type is removed, whoever made it; removing what is not there is information, never a problem. A policy that
/// was added with a callback has no type to name and cannot be removed. The items that are left keep their order.
/// </para>
/// <para>
/// <b>Scope: the whole container.</b> Every verb of this class belongs to the whole container, whatever builder it is called on, and records itself in the feature log (<see cref="FeatureCatalog"/>) on the governance seam with the
/// container scope, under the owner of NetTiller.Core, with a key that holds the kind of the item and the name of its type (<c>audit-sink.MySink</c>). A call from the builder of a credential domain is information that it applies to every
/// domain, not a registration for that domain only, and never a problem. The items apply positionally, in the order of the calls: there is no numeric priority for sinks, hooks, policies or filters. An item that another package added
/// under the same key is a problem, and the call changes nothing.
/// </para>
/// </remarks>
public static class GovernanceBuilderExtensions
{
	/// <summary>The kind in the key of an audit sink.</summary>
	private const string AUDIT_SINK = "audit-sink";

	/// <summary>The kind in the key of an approval hook.</summary>
	private const string APPROVAL_HOOK = "approval-hook";

	/// <summary>The kind in the key of a command policy that was added by type or as an instance.</summary>
	private const string COMMAND_POLICY = "command-policy";

	/// <summary>The key of the command policies that were added with a callback; a callback cannot be compared, so they are one item in the log.</summary>
	private const string COMMAND_POLICY_CALLBACK = "command-policy.delegate";

	/// <summary>The kind in the key of an operation filter.</summary>
	private const string OPERATION_FILTER = "operation-filter";

	/// <summary>The kind in the key of a session write gate.</summary>
	private const string SESSION_WRITE_GATE = "session-write-gate";

	/// <summary>The kind in the key of a connection guard.</summary>
	private const string CONNECTION_GUARD = "connection-guard";

	/// <summary>Adds <typeparamref name="T"/> to the sinks that receive the audit events of the client.</summary>
	/// <typeparam name="T">The sink implementation; it is created by the container as a singleton.</typeparam>
	/// <param name="builder">The governance scope builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>The sink is shared by every credential domain whichever builder adds it, and registered once: adding the same type again, as a type or as an instance, changes nothing.</para>
	/// </remarks>
	public static IGovernanceBuilder AddAuditSink<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] T>(this IGovernanceBuilder builder)
		where T : class, IAuditSink
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (FeatureOperations.Add(builder, FeatureOwners.CORE, FeatureSeams.GOVERNANCE, FeatureOperations.KeyOf(builder, FeatureSeams.GOVERNANCE, AUDIT_SINK, typeof(T)), FeatureScope.Container)
			&& !SinkRegistrations.Holds(builder.Services, typeof(IAuditSink), serviceKey: null, typeof(T)))
		{
			builder.Services.AddSingleton<IAuditSink, T>();
		}

		return builder;
	}

	/// <summary>Adds an instance to the sinks that receive the audit events of the client.</summary>
	/// <param name="builder">The governance scope builder.</param>
	/// <param name="sink">The sink; the container does not dispose it.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="sink"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>The domains and the rule of one sink of each type are those of <see cref="AddAuditSink{T}"/>: adding a second instance of a type that is registered does nothing, and the first one stays. The instance is shared by all callers, so it must be safe for concurrent calls.</para>
	/// </remarks>
	public static IGovernanceBuilder AddAuditSink(this IGovernanceBuilder builder, IAuditSink sink)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(sink);

		if (FeatureOperations.Add(builder, FeatureOwners.CORE, FeatureSeams.GOVERNANCE, FeatureOperations.KeyOf(builder, FeatureSeams.GOVERNANCE, AUDIT_SINK, sink.GetType()), FeatureScope.Container)
			&& !SinkRegistrations.Holds(builder.Services, typeof(IAuditSink), serviceKey: null, sink.GetType()))
		{
			builder.Services.AddSingleton(sink);
		}

		return builder;
	}

	/// <summary>Removes <typeparamref name="T"/> from the sinks that receive the audit events of the client.</summary>
	/// <typeparam name="T">The sink implementation.</typeparam>
	/// <param name="builder">The governance scope builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>Every registration of the sink type is removed, whether it was added as a type or as an instance and whoever made it. Removing a sink that is not there is information, not a problem. The other sinks keep their order.</para>
	/// </remarks>
	public static IGovernanceBuilder RemoveAuditSink<T>(this IGovernanceBuilder builder)
		where T : class, IAuditSink
	{
		ArgumentNullException.ThrowIfNull(builder);

		return Remove(builder, typeof(IAuditSink), AUDIT_SINK, typeof(T));
	}

	/// <summary>Removes the sink of the type of an instance from the sinks that receive the audit events of the client.</summary>
	/// <param name="builder">The governance scope builder.</param>
	/// <param name="sink">An instance of the type to remove; the sink that was added is removed, whichever instance it is.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="sink"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>The rules are those of <see cref="RemoveAuditSink{T}"/>: sinks are identified by their type, as <see cref="AddAuditSink(IGovernanceBuilder, IAuditSink)"/> identifies them.</para>
	/// </remarks>
	public static IGovernanceBuilder RemoveAuditSink(this IGovernanceBuilder builder, IAuditSink sink)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(sink);

		return Remove(builder, typeof(IAuditSink), AUDIT_SINK, sink.GetType());
	}

	/// <summary>Adds <typeparamref name="T"/> to the hooks that approve or refuse the operations of the client.</summary>
	/// <typeparam name="T">The hook implementation; it is created by the container as a singleton.</typeparam>
	/// <param name="builder">The governance scope builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The hook is shared by every credential domain whichever builder adds it, and registered once: adding the same type again, as a type or as an instance, changes nothing. The hooks are asked in registration order, the first
	/// denial wins, and a hook that throws or does not answer within <see cref="NetTillerOptions.ApprovalTimeout"/> denies; see <see cref="IApprovalHook"/> for the contract. The filter that asks them is created by the
	/// client for each credential domain, so the timeout is the one of the domain of the call.
	/// </para>
	/// </remarks>
	public static IGovernanceBuilder AddApprovalHook<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] T>(this IGovernanceBuilder builder)
		where T : class, IApprovalHook
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (FeatureOperations.Add(builder, FeatureOwners.CORE, FeatureSeams.GOVERNANCE, FeatureOperations.KeyOf(builder, FeatureSeams.GOVERNANCE, APPROVAL_HOOK, typeof(T)), FeatureScope.Container)
			&& !SinkRegistrations.Holds(builder.Services, typeof(IApprovalHook), serviceKey: null, typeof(T)))
		{
			builder.Services.AddSingleton<IApprovalHook, T>();
		}

		return builder;
	}

	/// <summary>Adds an instance to the hooks that approve or refuse the operations of the client.</summary>
	/// <param name="builder">The governance scope builder.</param>
	/// <param name="hook">The hook; the container does not dispose it.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="hook"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>The domains and the rule of one hook of each type are those of <see cref="AddApprovalHook{T}"/>: adding a second instance of a type that is registered does nothing, and the first one stays. The instance is shared by all callers, so it must be safe for concurrent calls.</para>
	/// </remarks>
	public static IGovernanceBuilder AddApprovalHook(this IGovernanceBuilder builder, IApprovalHook hook)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(hook);

		if (FeatureOperations.Add(builder, FeatureOwners.CORE, FeatureSeams.GOVERNANCE, FeatureOperations.KeyOf(builder, FeatureSeams.GOVERNANCE, APPROVAL_HOOK, hook.GetType()), FeatureScope.Container)
			&& !SinkRegistrations.Holds(builder.Services, typeof(IApprovalHook), serviceKey: null, hook.GetType()))
		{
			builder.Services.AddSingleton(hook);
		}

		return builder;
	}

	/// <summary>Removes <typeparamref name="T"/> from the hooks that approve or refuse the operations of the client.</summary>
	/// <typeparam name="T">The hook implementation.</typeparam>
	/// <param name="builder">The governance scope builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>Every registration of the hook type is removed, whether it was added as a type or as an instance and whoever made it. Removing a hook that is not there is information, not a problem. The other hooks keep their order.</para>
	/// </remarks>
	public static IGovernanceBuilder RemoveApprovalHook<T>(this IGovernanceBuilder builder)
		where T : class, IApprovalHook
	{
		ArgumentNullException.ThrowIfNull(builder);

		return Remove(builder, typeof(IApprovalHook), APPROVAL_HOOK, typeof(T));
	}

	/// <summary>Removes the hook of the type of an instance from the hooks that approve or refuse the operations of the client.</summary>
	/// <param name="builder">The governance scope builder.</param>
	/// <param name="hook">An instance of the type to remove; the hook that was added is removed, whichever instance it is.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="hook"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>The rules are those of <see cref="RemoveApprovalHook{T}"/>: hooks are identified by their type, as <see cref="AddApprovalHook(IGovernanceBuilder, IApprovalHook)"/> identifies them.</para>
	/// </remarks>
	public static IGovernanceBuilder RemoveApprovalHook(this IGovernanceBuilder builder, IApprovalHook hook)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(hook);

		return Remove(builder, typeof(IApprovalHook), APPROVAL_HOOK, hook.GetType());
	}

	/// <summary>Adds the reference command policy, over the deny and allow patterns that <paramref name="configure"/> sets.</summary>
	/// <param name="builder">The governance scope builder.</param>
	/// <param name="configure">Sets the patterns; it runs at once, once.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">A pattern is null, empty or white space, has more than 1024 characters, is not a regular expression, or is not runnable on the linear-time engine; the message is fixed text that never repeats the pattern, and nothing is registered.</exception>
	/// <remarks>
	/// <para>
	/// The semantics, the matching rules and the checks of the patterns are those of <see cref="CommandPolicyOptions"/>: deny wins over allow, an empty allow list allows everything that is not denied, matching ignores case unless
	/// asked otherwise, and the patterns run on the linear-time engine. The policy is shared by every credential domain whichever builder adds it.
	/// </para>
	/// <para>
	/// <b>Not idempotent.</b> Each call adds one policy, and the policies all have to allow a command, in registration order; this form is not kept once by type, because two calls differ in their patterns and a delegate cannot be
	/// compared. Calling it twice with the same delegate adds two equal policies. The feature log holds one item for all the calls of this form, with the key <c>command-policy.delegate</c>, and the second call adds a policy and writes no
	/// second record. A policy that was added this way has no type to name, so no <c>Remove</c> verb removes it.
	/// </para>
	/// </remarks>
	public static IGovernanceBuilder AddCommandPolicy(this IGovernanceBuilder builder, Action<CommandPolicyOptions> configure)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);

		CommandPolicyOptions options = new();
		configure(options);

		// The patterns are compiled, and refused, here, so that an unusable one fails the call that added it and nothing is registered.
		builder.Services.AddSingleton<ICommandPolicy>(CommandPolicy.Create(options, nameof(configure)));
		_ = FeatureOperations.Add(builder, FeatureOwners.CORE, FeatureSeams.GOVERNANCE, COMMAND_POLICY_CALLBACK, FeatureScope.Container);
		return builder;
	}

	/// <summary>Adds <typeparamref name="T"/> to the policies that judge the commands of a request.</summary>
	/// <typeparam name="T">The policy implementation; it is created by the container as a singleton.</typeparam>
	/// <param name="builder">The governance scope builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The policy is shared by every credential domain whichever builder adds it, and registered once by type: adding the same type again, as a type or as an instance, changes nothing. The policies are asked in registration order,
	/// all must allow, and the first denial wins; a policy that throws denies. See <see cref="ICommandPolicy"/> for the contract and its limit.
	/// </para>
	/// </remarks>
	public static IGovernanceBuilder AddCommandPolicy<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] T>(this IGovernanceBuilder builder)
		where T : class, ICommandPolicy
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (FeatureOperations.Add(builder, FeatureOwners.CORE, FeatureSeams.GOVERNANCE, FeatureOperations.KeyOf(builder, FeatureSeams.GOVERNANCE, COMMAND_POLICY, typeof(T)), FeatureScope.Container)
			&& !SinkRegistrations.Holds(builder.Services, typeof(ICommandPolicy), serviceKey: null, typeof(T)))
		{
			builder.Services.AddSingleton<ICommandPolicy, T>();
		}

		return builder;
	}

	/// <summary>Adds an instance to the policies that judge the commands of a request.</summary>
	/// <param name="builder">The governance scope builder.</param>
	/// <param name="policy">The policy; the container does not dispose it.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="policy"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>The domains and the rule of one policy of each type are those of
	/// <see cref="AddCommandPolicy{T}(IGovernanceBuilder)"/>: adding a second instance of a type that is registered does
	/// nothing, and the first one stays. The instance is shared by all callers, so it must be safe for concurrent
	/// calls.</para>
	/// </remarks>
	public static IGovernanceBuilder AddCommandPolicy(this IGovernanceBuilder builder, ICommandPolicy policy)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(policy);

		if (FeatureOperations.Add(builder, FeatureOwners.CORE, FeatureSeams.GOVERNANCE, FeatureOperations.KeyOf(builder, FeatureSeams.GOVERNANCE, COMMAND_POLICY, policy.GetType()), FeatureScope.Container)
			&& !SinkRegistrations.Holds(builder.Services, typeof(ICommandPolicy), serviceKey: null, policy.GetType()))
		{
			builder.Services.AddSingleton(policy);
		}

		return builder;
	}

	/// <summary>Removes <typeparamref name="T"/> from the policies that judge the commands of a request.</summary>
	/// <typeparam name="T">The policy implementation.</typeparam>
	/// <param name="builder">The governance scope builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>Every registration of the policy type is removed, whether it was added as a type or as an instance and whoever made it. Removing a policy that is not there is information, not a problem. The policies that were added with a callback are not touched.</para>
	/// </remarks>
	public static IGovernanceBuilder RemoveCommandPolicy<T>(this IGovernanceBuilder builder)
		where T : class, ICommandPolicy
	{
		ArgumentNullException.ThrowIfNull(builder);

		return Remove(builder, typeof(ICommandPolicy), COMMAND_POLICY, typeof(T));
	}

	/// <summary>Removes the policy of the type of an instance from the policies that judge the commands of a request.</summary>
	/// <param name="builder">The governance scope builder.</param>
	/// <param name="policy">An instance of the type to remove; the policy that was added is removed, whichever instance it is.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="policy"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>The rules are those of <see cref="RemoveCommandPolicy{T}"/>: policies are identified by their type, as <see cref="AddCommandPolicy(IGovernanceBuilder, ICommandPolicy)"/> identifies them.</para>
	/// </remarks>
	public static IGovernanceBuilder RemoveCommandPolicy(this IGovernanceBuilder builder, ICommandPolicy policy)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(policy);

		return Remove(builder, typeof(ICommandPolicy), COMMAND_POLICY, policy.GetType());
	}

	/// <summary>Adds <typeparamref name="T"/> to the filters that wrap every operation of the client.</summary>
	/// <typeparam name="T">The filter implementation; it is created by the container as a singleton.</typeparam>
	/// <param name="builder">The governance scope builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// Filters run in the order they are added, the first one outermost, and inside the telemetry, audit and approval filters of the client (see <see cref="INetTillerOperationFilter"/>). A filter is registered once: adding the
	/// same implementation again, from this or another builder, changes nothing. The filters are shared by every credential domain of the container; <see cref="DeviceOperationContext.CredentialDomain"/>
	/// tells a filter which domain a call belongs to. A filter can also be registered directly as an <see cref="INetTillerOperationFilter"/> singleton.
	/// </para>
	/// </remarks>
	public static IGovernanceBuilder AddOperationFilter<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] T>(this IGovernanceBuilder builder)
		where T : class, INetTillerOperationFilter
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (FeatureOperations.Add(builder, FeatureOwners.CORE, FeatureSeams.GOVERNANCE, FeatureOperations.KeyOf(builder, FeatureSeams.GOVERNANCE, OPERATION_FILTER, typeof(T)), FeatureScope.Container))
		{
			builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<INetTillerOperationFilter, T>());
		}

		return builder;
	}

	/// <summary>Removes <typeparamref name="T"/> from the filters that wrap every operation of the client.</summary>
	/// <typeparam name="T">The filter implementation.</typeparam>
	/// <param name="builder">The governance scope builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>Every registration of the filter type is removed, also one that was registered directly as an <see cref="INetTillerOperationFilter"/> singleton, and whoever made it. Removing a filter that is not there is information, not a problem. The other filters keep their order.</para>
	/// </remarks>
	public static IGovernanceBuilder RemoveOperationFilter<T>(this IGovernanceBuilder builder)
		where T : class, INetTillerOperationFilter
	{
		ArgumentNullException.ThrowIfNull(builder);

		return Remove(builder, typeof(INetTillerOperationFilter), OPERATION_FILTER, typeof(T));
	}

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

	// The registrations go first, whatever the log holds, because a host may have registered the type itself; the log then says whether the item was in force.
	private static IGovernanceBuilder Remove(IGovernanceBuilder builder, Type serviceType, string kind, Type implementation)
	{
		_ = SinkRegistrations.RemoveAll(builder.Services, serviceType, serviceKey: null, implementation);
		_ = FeatureOperations.Remove(builder, FeatureOwners.CORE, FeatureSeams.GOVERNANCE, FeatureOperations.KeyOf(builder, FeatureSeams.GOVERNANCE, kind, implementation), FeatureScope.Container);
		return builder;
	}
}
